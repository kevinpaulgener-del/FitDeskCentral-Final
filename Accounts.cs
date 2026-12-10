// FitDesk Central - sign-in accounts for members and trainers (stored in MongoDB, collection "accounts").
//
//  - Passwords are NEVER stored as text. Each account keeps a random salt and a PBKDF2-SHA256 hash.
//    (PBKDF2 = a slow, standard way to turn a password into a hash, so stolen data is hard to crack.)
//  - 5 wrong passwords lock the account for 15 minutes.
//  - Every account has a VERIFICATION CODE printed on the back of the ID card. "Forgot password" asks for it.
//    It is stored as text on purpose, because the ID card must be able to show it. 5 wrong codes lock the
//    reset for 15 minutes, so it cannot be guessed.
//  - An account is created automatically the first time a member or trainer is seen. For now it starts with the
//    old demo password (member123 / trainer123): the person should change it with "Forgot password".
//  - Front desk staff still use MockData for now.

#nullable disable

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FitDeskCentral
{
    internal static class AccountStore
    {
        private sealed class Account
        {
            public string Id;                 // FD-004218 or TR-0001
            public UserRole Role;
            public byte[] Salt;
            public byte[] Hash;
            public int Iterations;
            public string Code;               // verification code on the back of the ID
            public int Failed;                // wrong passwords in a row
            public DateTime? LockUntil;
            public int ResetFailed;           // wrong verification codes in a row
            public DateTime? ResetLockUntil;
        }

        private const int HashIterations = 210000;
        private const int MaxAttempts = 5;
        private const int LockMinutes = 15;
        public const int MinPasswordLength = 8;

        private static readonly Dictionary<string, Account> Accounts = new Dictionary<string, Account>(StringComparer.OrdinalIgnoreCase);

        private static IMongoCollection<BsonDocument> Col
        {
            get { return Db.Database.GetCollection<BsonDocument>("accounts"); }
        }

        // ------------------------------------------------------------ startup

        public static void LoadAll()
        {
            Accounts.Clear();
            foreach (BsonDocument d in Col.Find(FilterDefinition<BsonDocument>.Empty).ToList())
            {
                Account a = FromDoc(d);
                Accounts[a.Id] = a;
            }
        }

        // ------------------------------------------------------------ public API

        /// <summary>The verification code printed on the back of this member's or trainer's ID card.</summary>
        public static string CodeOf(string id)
        {
            return Ensure(id).Code;
        }

        /// <summary>Checks a member or trainer sign-in. On failure, error says why (wrong password or locked).</summary>
        public static bool Verify(UserRole role, string user, string password, out string error)
        {
            error = "Incorrect ID or password for this role.";
            string id = ResolveId(role, user);
            if (id == null) { return false; }

            Account a = Ensure(id);
            string locked = LockMessage(a.LockUntil);
            if (locked != null) { error = locked; return false; }

            if (PasswordMatches(a, password))
            {
                if (a.Failed != 0 || a.LockUntil.HasValue)
                {
                    a.Failed = 0;
                    a.LockUntil = null;
                    Save(a);
                }
                return true;
            }

            a.Failed++;
            if (a.Failed >= MaxAttempts)
            {
                a.Failed = 0;
                a.LockUntil = DateTime.Now.AddMinutes(LockMinutes);
                error = LockMessage(a.LockUntil);
            }
            Save(a);
            return false;
        }

        /// <summary>
        /// "Forgot password": the person proves who they are with the verification code from the back of
        /// their ID, then chooses a new password.
        /// </summary>
        public static bool ResetPassword(UserRole role, string user, string code, string newPassword, out string error)
        {
            error = "The ID or the verification code is not correct.";
            string id = ResolveId(role, user);
            if (id == null) { return false; }

            Account a = Ensure(id);
            string locked = LockMessage(a.ResetLockUntil);
            if (locked != null) { error = locked; return false; }

            bool codeOk = SameText(Normalize(code), Normalize(a.Code));
            if (!codeOk)
            {
                a.ResetFailed++;
                if (a.ResetFailed >= MaxAttempts)
                {
                    a.ResetFailed = 0;
                    a.ResetLockUntil = DateTime.Now.AddMinutes(LockMinutes);
                    error = LockMessage(a.ResetLockUntil);
                }
                Save(a);
                return false;
            }

            if (newPassword == null || newPassword.Length < MinPasswordLength)
            {
                error = "The new password must have at least " + MinPasswordLength + " characters.";
                return false;
            }

            SetPassword(a, newPassword);
            a.Failed = 0;
            a.LockUntil = null;
            a.ResetFailed = 0;
            a.ResetLockUntil = null;
            Save(a);
            error = null;
            return true;
        }

        /// <summary>Deletes a member's sign-in account (used when the front desk deletes the member).</summary>
        public static void Remove(string id)
        {
            Accounts.Remove(id);
            if (!Pages.DataStore.Online) { return; }
            try { Col.DeleteOne(Builders<BsonDocument>.Filter.Eq("_id", id)); }
            catch (Exception ex) { Pages.DataStore.Warn(ex); }
        }

        // ------------------------------------------------------------ helpers

        private static string ResolveId(UserRole role, string user)
        {
            string key = (user ?? "").Trim();
            if (key.Length == 0) { return null; }
            if (role == UserRole.Member)
            {
                Member m = Portal.MemberPortal.FindMember(key);
                return m != null ? m.Id : null;
            }
            if (role == UserRole.Trainer)
            {
                Training.TrainerRecord t = Training.TrainerDirectory.Find(key);
                return t != null ? t.Id : null;
            }
            return null;
        }

        private static string LockMessage(DateTime? until)
        {
            if (!until.HasValue || until.Value <= DateTime.Now) { return null; }
            int minutes = (int)Math.Ceiling((until.Value - DateTime.Now).TotalMinutes);
            return "Too many wrong attempts. Try again in " + minutes + (minutes == 1 ? " minute." : " minutes.");
        }

        private static string Normalize(string text)
        {
            return (text ?? "").Trim().ToUpperInvariant();
        }

        private static bool SameText(string a, string b)
        {
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
        }

        private static byte[] Derive(string password, byte[] salt, int iterations)
        {
            return Rfc2898DeriveBytes.Pbkdf2(password ?? "", salt, iterations, HashAlgorithmName.SHA256, 32);
        }

        private static bool PasswordMatches(Account a, string password)
        {
            byte[] test = Derive(password, a.Salt, a.Iterations);
            return CryptographicOperations.FixedTimeEquals(test, a.Hash);
        }

        private static void SetPassword(Account a, string password)
        {
            a.Salt = RandomNumberGenerator.GetBytes(16);
            a.Iterations = HashIterations;
            a.Hash = Derive(password, a.Salt, a.Iterations);
        }

        /// <summary>Like FD-88419-XP-902 (prefix, 5 digits, 2 letters, 3 digits). Letters I and O are left out.</summary>
        private static string NewCode(string id)
        {
            const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            string prefix = id.StartsWith("TR-", StringComparison.OrdinalIgnoreCase) ? "TR" : "FD";
            var sb = new StringBuilder(prefix + "-");
            for (int i = 0; i < 5; i++) { sb.Append(RandomNumberGenerator.GetInt32(10)); }
            sb.Append('-');
            for (int i = 0; i < 2; i++) { sb.Append(letters[RandomNumberGenerator.GetInt32(letters.Length)]); }
            sb.Append('-');
            for (int i = 0; i < 3; i++) { sb.Append(RandomNumberGenerator.GetInt32(10)); }
            return sb.ToString();
        }

        /// <summary>Finds the account, or creates it (default password, new verification code) the first time.</summary>
        private static Account Ensure(string id)
        {
            Account a;
            if (Accounts.TryGetValue(id, out a)) { return a; }

            bool trainer = id.StartsWith("TR-", StringComparison.OrdinalIgnoreCase);
            a = new Account { Id = id, Role = trainer ? UserRole.Trainer : UserRole.Member, Code = NewCode(id) };
            SetPassword(a, trainer ? "trainer123" : "member123");
            Accounts[id] = a;
            Save(a);
            return a;
        }

        // ------------------------------------------------------------ storage

        private static void Save(Account a)
        {
            if (!Pages.DataStore.Online) { return; }
            try
            {
                var doc = new BsonDocument
                {
                    { "_id", a.Id },
                    { "role", a.Role.ToString() },
                    { "algorithm", "PBKDF2-SHA256" },
                    { "iterations", a.Iterations },
                    { "salt", new BsonBinaryData(a.Salt) },
                    { "passwordHash", new BsonBinaryData(a.Hash) },
                    { "verificationCode", a.Code },
                    { "failedAttempts", a.Failed },
                    { "lockUntil", a.LockUntil.HasValue ? (BsonValue)Pages.DataStore.Instant(a.LockUntil.Value) : BsonNull.Value },
                    { "resetFailedAttempts", a.ResetFailed },
                    { "resetLockUntil", a.ResetLockUntil.HasValue ? (BsonValue)Pages.DataStore.Instant(a.ResetLockUntil.Value) : BsonNull.Value }
                };
                Col.ReplaceOne(Builders<BsonDocument>.Filter.Eq("_id", a.Id), doc, new ReplaceOptions { IsUpsert = true });
            }
            catch (Exception ex) { Pages.DataStore.Warn(ex); }
        }

        private static Account FromDoc(BsonDocument d)
        {
            var a = new Account
            {
                Id = d["_id"].AsString,
                Role = (UserRole)Enum.Parse(typeof(UserRole), d.GetValue("role", "Member").AsString),
                Iterations = d["iterations"].ToInt32(),
                Salt = d["salt"].AsBsonBinaryData.Bytes,
                Hash = d["passwordHash"].AsBsonBinaryData.Bytes,
                Code = d.GetValue("verificationCode", "").AsString,
                Failed = d.GetValue("failedAttempts", 0).ToInt32(),
                ResetFailed = d.GetValue("resetFailedAttempts", 0).ToInt32()
            };
            BsonValue v;
            if (d.TryGetValue("lockUntil", out v) && v.IsBsonDateTime) { a.LockUntil = Pages.DataStore.FromInstant(v); }
            if (d.TryGetValue("resetLockUntil", out v) && v.IsBsonDateTime) { a.ResetLockUntil = Pages.DataStore.FromInstant(v); }
            return a;
        }
    }
}
