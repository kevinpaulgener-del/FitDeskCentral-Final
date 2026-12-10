// FitDesk Central - MongoDB storage for members and plans (step 2).
// Idea: the app keeps its lists in memory exactly as before (so every screen works unchanged).
//  - LoadAll() fills those lists from MongoDB once, when the app starts.
//  - SaveMember / SavePlan write each change to MongoDB straight after it happens.
// If MongoDB cannot be reached at startup, the app tells the user and does not start.

#nullable disable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FitDeskCentral.Pages
{
    internal static class DataStore
    {
        /// <summary>True when the data was loaded from MongoDB and changes are being saved to it.</summary>
        public static bool Online { get; private set; }

        private static bool _warned;

        private static IMongoCollection<BsonDocument> MembersCol
        {
            get { return Db.Database.GetCollection<BsonDocument>("members"); }
        }

        private static IMongoCollection<BsonDocument> PlansCol
        {
            get { return Db.Database.GetCollection<BsonDocument>("plans"); }
        }

        // ------------------------------------------------------------ startup

        /// <summary>Loads plans and members from MongoDB. Returns false (and tells the user) if that is not possible.</summary>
        public static bool LoadAll()
        {
            try
            {
                Db.Database.RunCommand<BsonDocument>(new BsonDocument("ping", 1));

                List<BsonDocument> planDocs = PlansCol.Find(FilterDefinition<BsonDocument>.Empty).ToList();
                if (planDocs.Count == 0)
                {
                    MessageBox.Show("The database has no plans yet. Add the plans in MongoDB Compass (collection fitdesk > plans) and start again.",
                        "FitDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                List<BsonDocument> memberDocs = MembersCol.Find(FilterDefinition<BsonDocument>.Empty).ToList();

                PageData.Plans.Clear();
                foreach (BsonDocument d in planDocs.OrderBy(x => x["price"].ToDecimal()))
                {
                    PageData.Plans.Add(PlanFromDoc(d));
                }

                PageData.Members.Clear();
                MockData.Members.Clear();
                foreach (BsonDocument d in memberDocs)
                {
                    if (d.GetValue("deleted", false).ToBoolean())
                    {
                        PageData.RememberDeletedId(d["_id"].AsString);   // deleted members stay out of the lists but keep their ID reserved
                        continue;
                    }
                    MemberRecord rec = MemberFromDoc(d);
                    PageData.Members.Add(rec);
                    MockData.Members.Add(new Member
                    {
                        Id = rec.Id,
                        Name = rec.Name,
                        Phone = rec.Phone,
                        Plan = rec.Plan,
                        ValidUntil = rec.ValidUntil
                    });
                }

                // membership payments
                PageData.Payments.Clear();
                int maxReceipt = 0;
                foreach (BsonDocument d in PaymentsCol.Find(FilterDefinition<BsonDocument>.Empty).ToList())
                {
                    PageData.Payments.Add(new PaymentRecord
                    {
                        Receipt = d["_id"].AsString,
                        When = FromInstant(d["when"]),
                        MemberId = d.GetValue("memberId", "").AsString,
                        MemberName = d.GetValue("memberName", "").AsString,
                        Plan = d.GetValue("plan", "").AsString,
                        Amount = d["amount"].ToDecimal(),
                        Method = d.GetValue("method", "").AsString,
                        Status = d.GetValue("status", "Paid").AsString
                    });
                    int n;
                    string r = d["_id"].AsString;
                    if (r.StartsWith("R-", StringComparison.Ordinal) && int.TryParse(r.Substring(2), out n) && n > maxReceipt) { maxReceipt = n; }
                }
                PageData.SetReceiptCounter(maxReceipt);

                // trainers, bookings with payments, workouts, milestones
                FitDeskCentral.Training.TrainingStore.LoadAll();

                // sign-in accounts (hashed passwords and ID verification codes)
                AccountStore.LoadAll();

                // fast "today's log, newest first" lookups
                CheckInsCol.Indexes.CreateOne(new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Descending("at")));

                Online = true;
                return true;
            }
            catch (Exception ex)
            {
                Online = false;
                MessageBox.Show("FitDesk cannot reach the database, so it cannot start.\nCheck that MongoDB is running, then open the app again.\n\n" + ex.Message,
                    "FitDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        // ------------------------------------------------------------ date helpers (shared with TrainingStore)

        /// <summary>A moment in time (booking start, payment time): local clock time stored as UTC.</summary>
        internal static BsonDateTime Instant(DateTime local)
        {
            return new BsonDateTime(DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime());
        }

        internal static DateTime FromInstant(BsonValue v)
        {
            return v.AsBsonDateTime.ToUniversalTime().ToLocalTime();
        }

        /// <summary>A calendar date (workout date, valid until): that date at 00:00 UTC, so it never shifts by a day.</summary>
        internal static BsonDateTime CalendarDate(DateTime d)
        {
            return new BsonDateTime(DateTime.SpecifyKind(d.Date, DateTimeKind.Utc));
        }

        internal static DateTime FromCalendarDate(BsonValue v)
        {
            return DateTime.SpecifyKind(v.AsBsonDateTime.ToUniversalTime().Date, DateTimeKind.Unspecified);
        }

        // ------------------------------------------------------------ membership payments

        private static IMongoCollection<BsonDocument> PaymentsCol
        {
            get { return Db.Database.GetCollection<BsonDocument>("membership_payments"); }
        }

        /// <summary>Saves a membership payment (a payment keeps the price it was paid at).</summary>
        public static void SavePayment(PaymentRecord p)
        {
            if (!Online) { return; }
            try
            {
                var doc = new BsonDocument
                {
                    { "_id", p.Receipt },
                    { "when", Instant(p.When) },
                    { "memberId", p.MemberId },
                    { "memberName", p.MemberName ?? "" },
                    { "plan", p.Plan ?? "" },
                    { "amount", new BsonDecimal128(p.Amount) },
                    { "method", p.Method ?? "" },
                    { "status", p.Status ?? "Paid" }
                };
                PaymentsCol.ReplaceOne(Builders<BsonDocument>.Filter.Eq("_id", p.Receipt), doc, new ReplaceOptions { IsUpsert = true });
            }
            catch (Exception ex) { Warn(ex); }
        }

        // ------------------------------------------------------------ check-ins

        internal sealed class CheckInEntry
        {
            public string Id;          // MongoDB id of the check-in (used by Undo)
            public DateTime When;      // local time
            public string MemberId;
            public string MemberName;
            public bool Granted;
        }

        private static IMongoCollection<BsonDocument> CheckInsCol
        {
            get { return Db.Database.GetCollection<BsonDocument>("checkins"); }
        }

        /// <summary>Saves one gate result (Granted or Denied) so the audit log survives closing the app. Returns its id.</summary>
        public static string SaveCheckIn(DateTime when, string memberId, string memberName, bool granted, string reason)
        {
            if (!Online) { return null; }
            try
            {
                ObjectId id = ObjectId.GenerateNewId();
                CheckInsCol.InsertOne(new BsonDocument
                {
                    { "_id", id },
                    { "at", new BsonDateTime(when.ToUniversalTime()) },
                    { "memberId", memberId },
                    { "memberName", memberName ?? "" },
                    { "result", granted ? "Granted" : "Denied" },
                    { "reason", reason ?? "" },
                    { "gate", "Gate 1" },
                    { "staff", "Front desk" }
                });
                return id.ToString();
            }
            catch (Exception ex) { Warn(ex); return null; }
        }

        /// <summary>
        /// Undo: the check-in is marked as voided (who and when), not erased, so there is still a trail.
        /// Voided check-ins no longer show in the log and no longer count towards people inside.
        /// </summary>
        public static bool VoidCheckIn(string checkInId)
        {
            if (!Online || string.IsNullOrEmpty(checkInId)) { return true; }
            try
            {
                ObjectId oid;
                if (!ObjectId.TryParse(checkInId, out oid)) { return false; }
                var update = Builders<BsonDocument>.Update
                    .Set("voided", true)
                    .Set("voidedAt", new BsonDateTime(DateTime.UtcNow))
                    .Set("voidedBy", "Front desk");
                CheckInsCol.UpdateOne(Builders<BsonDocument>.Filter.Eq("_id", oid), update);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Check-ins from the given local time onwards, oldest first.</summary>
        public static List<CheckInEntry> LoadCheckIns(DateTime sinceLocal)
        {
            var list = new List<CheckInEntry>();
            if (!Online) { return list; }
            try
            {
                var filter = Builders<BsonDocument>.Filter.And(
                    Builders<BsonDocument>.Filter.Gte("at", new BsonDateTime(sinceLocal.ToUniversalTime())),
                    Builders<BsonDocument>.Filter.Ne("voided", true));
                foreach (BsonDocument d in CheckInsCol.Find(filter).Sort(Builders<BsonDocument>.Sort.Ascending("at")).ToList())
                {
                    list.Add(new CheckInEntry
                    {
                        Id = d["_id"].ToString(),
                        When = d["at"].AsBsonDateTime.ToUniversalTime().ToLocalTime(),
                        MemberId = d.GetValue("memberId", "").AsString,
                        MemberName = d.GetValue("memberName", "").AsString,
                        Granted = d.GetValue("result", "").AsString == "Granted"
                    });
                }
            }
            catch (Exception ex) { Warn(ex); }
            return list;
        }

        // ------------------------------------------------------------ saving (called by PageData)

        public static void SaveMember(MemberRecord m)
        {
            if (!Online) { return; }
            try { UpsertMember(m); }
            catch (Exception ex) { Warn(ex); }
        }

        /// <summary>
        /// Deleting a member keeps the record as "deleted" (so the ID is never given to someone else and old payments
        /// and workouts still make sense). Phone and email are erased.
        /// </summary>
        public static void MarkMemberDeleted(string memberId)
        {
            if (!Online) { return; }
            try
            {
                var update = Builders<BsonDocument>.Update
                    .Set("deleted", true)
                    .Set("deletedAt", new BsonDateTime(DateTime.UtcNow))
                    .Unset("phone").Unset("phoneDigits").Unset("email").Unset("nameLower");
                MembersCol.UpdateOne(Builders<BsonDocument>.Filter.Eq("_id", memberId), update);
            }
            catch (Exception ex) { Warn(ex); }
        }

        public static void SavePlan(PlanRecord p)
        {
            if (!Online) { return; }
            try { UpsertPlan(p); }
            catch (Exception ex) { Warn(ex); }
        }

        internal static void Warn(Exception ex)
        {
            if (_warned) { return; }
            _warned = true;
            MessageBox.Show("The change could not be saved to MongoDB.\n\n" + ex.Message,
                "FitDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private static void UpsertMember(MemberRecord m)
        {
            var doc = new BsonDocument
            {
                { "_id", m.Id },
                { "name", m.Name ?? "" },
                { "nameLower", (m.Name ?? "").ToLowerInvariant() },       // for fast searching later
                { "phone", m.Phone ?? "" },
                { "phoneDigits", PageData.Digits(m.Phone) },              // digits only, for phone search
                { "email", m.Email ?? "" },
                { "plan", m.Plan ?? "" },
                // validUntil is a calendar date, stored as that date at 00:00 UTC so it can never shift by a day.
                { "validUntil", new BsonDateTime(DateTime.SpecifyKind(m.ValidUntil.Date, DateTimeKind.Utc)) }
            };
            MembersCol.ReplaceOne(Builders<BsonDocument>.Filter.Eq("_id", m.Id), doc,
                new ReplaceOptions { IsUpsert = true });
        }

        private static void UpsertPlan(PlanRecord p)
        {
            var lines = new BsonArray();
            foreach (string line in (p.Benefits ?? "").Split('\n'))
            {
                string t = line.Trim();
                if (t.Length > 0) { lines.Add(t); }
            }
            var doc = new BsonDocument
            {
                { "_id", p.Name },
                { "tier", p.Tier ?? "" },
                { "months", p.Months },
                { "price", new BsonDecimal128(p.Price) },                 // exact money, no floating point
                { "benefits", lines },
                { "active", p.Active }
            };
            PlansCol.ReplaceOne(Builders<BsonDocument>.Filter.Eq("_id", p.Name), doc,
                new ReplaceOptions { IsUpsert = true });
        }

        // ------------------------------------------------------------ reading

        private static MemberRecord MemberFromDoc(BsonDocument d)
        {
            DateTime until = d["validUntil"].AsBsonDateTime.ToUniversalTime().Date;
            return new MemberRecord
            {
                Id = d["_id"].AsString,
                Name = d.GetValue("name", "").AsString,
                Phone = d.GetValue("phone", "").AsString,
                Email = d.GetValue("email", "").AsString,
                Plan = d.GetValue("plan", "").AsString,
                ValidUntil = DateTime.SpecifyKind(until, DateTimeKind.Unspecified)
            };
        }

        private static PlanRecord PlanFromDoc(BsonDocument d)
        {
            string benefits = "";
            BsonValue b;
            if (d.TryGetValue("benefits", out b) && b.IsBsonArray)
            {
                benefits = string.Join("\n", b.AsBsonArray.Select(x => x.AsString));
            }
            return new PlanRecord
            {
                Name = d["_id"].AsString,
                Tier = d.GetValue("tier", "").AsString,
                Months = d["months"].ToInt32(),       // ToInt32 also accepts numbers the shell saved as double
                Price = d["price"].ToDecimal(),
                Benefits = benefits,
                Active = d.GetValue("active", true).ToBoolean()
            };
        }
    }
}
