using System;
using System.Collections.Generic;
using System.Linq;

namespace FitDeskCentral
{
    public enum UserRole { Member, Trainer, FrontDesk }

    public class Member
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Phone { get; set; }
        public string Plan { get; set; }
        public DateTime ValidUntil { get; set; }

        public bool IsActive { get { return ValidUntil.Date >= DateTime.Today; } }

        public string Initials
        {
            get
            {
                var p = Name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 1) return p[0].Substring(0, 1).ToUpper();
                return (p[0].Substring(0, 1) + p[1].Substring(0, 1)).ToUpper();
            }
        }

        public override string ToString() { return Name; }
    }

    /// <summary>Hardcoded mock data. Replace with a real data layer later.</summary>
    public static class MockData
    {
        // Members are loaded from MongoDB when the app starts (see DataStore.LoadAll).
        public static readonly List<Member> Members = new List<Member>();

        public static Member Find(string id)
        {
            return Members.FirstOrDefault(m => m.Id == id);
        }

        public static string DemoHint(UserRole role)
        {
            switch (role)
            {
                case UserRole.Trainer: return "Demo login: TR-0001 / trainer123";
                case UserRole.FrontDesk: return "Demo login: lea.cruz / desk123";
                default: return "Demo login: FD-004218 / member123";
            }
        }

        public static bool ValidateLogin(UserRole role, string user, string pass)
        {
            Func<string, bool> is_ = s => string.Equals(user, s, StringComparison.OrdinalIgnoreCase);
            switch (role)
            {
                case UserRole.Member:
                    return pass == "member123" && (Members.Any(m => is_(m.Id)) || is_("carlo.mendoza@example.com"));
                case UserRole.Trainer:
                    return pass == "trainer123" && (is_("TR-0001") || is_("trainer@fitdesk.com"));
                case UserRole.FrontDesk:
                    return pass == "desk123" && (is_("ST-0001") || is_("lea.cruz") || is_("lea.cruz@fitdesk.com"));
                default:
                    return false;
            }
        }
    }
}