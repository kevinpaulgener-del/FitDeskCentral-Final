// FitDesk Central - trainer scheduling, per-session payments, workout logs and progress (data and rules).
//
// Needs: Models.cs (Member, MockData) and MembersBillingPages.cs (PageData.PaymentMethods).
// Lives in the namespace FitDeskCentral.Training. In-memory sample data, like the rest of the prototype:
// when the database arrives, the lists below become tables and the rules below become constraints.
//
// THE RULES (all in TrainingData):
//  - A slot is one hour. It is bookable when the trainer's weekly hours (or a one-off "open") make it open,
//    it is in the future, and nobody holds an active booking for it.
//  - No double booking: a trainer can have only one active booking per hour, and a member can have only
//    one active session per hour (even with different trainers). The check and the booking happen together.
//  - Only members with an active membership can book, and the membership must still run on the session day.
//  - The member pays the trainer's fee when booking. Cancelling 24 hours or more ahead is refunded; a later
//    cancellation keeps the fee for the trainer. When the trainer cancels, the member is always refunded.
//  - The trainer earns the fee once the session is marked attended (or no-show, or a late cancellation).

#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FitDeskCentral.Pages;

namespace FitDeskCentral.Training
{
    // ================================================================== records

    internal sealed class TrainerRecord
    {
        public string Id;
        public string Name;
        public string Specialty;
        public string Email;
        public decimal Fee;                              // pesos per one-hour session
        public bool[] WorkDays = new bool[7];            // Monday first
        public int StartHour = 8;                        // first bookable hour
        public int EndHour = 17;                         // first hour that is NOT bookable (17 = last session starts at 16:00)

        public override string ToString()
        {
            return Name + "  -  " + Specialty + "  (" + PageStyle.Money(Fee) + " per session)";
        }
    }

    internal enum BookingStatus
    {
        Booked,
        Completed,
        NoShow,
        Cancelled
    }

    internal sealed class BookingRecord
    {
        public string Id;
        public string TrainerId;
        public string MemberId;
        public DateTime Start;
        public decimal Fee;
        public BookingStatus Status;
        public bool Refunded;          // for a cancelled booking: was the member refunded?
        public string CancelledBy;     // "Member" or "Trainer"
        public string PaymentReceipt;
    }

    /// <summary>What a member paid a trainer for one session.</summary>
    internal sealed class SessionPayment
    {
        public string Receipt;
        public string BookingId;
        public string MemberId;
        public string TrainerId;
        public DateTime When;
        public decimal Amount;
        public string Method;
        public string Status;          // "Paid" or "Refunded"
    }

    internal sealed class ExerciseEntry
    {
        public string Name;
        public int Sets;
        public int Reps;
        public decimal WeightKg;

        public decimal Volume { get { return Sets * Reps * WeightKg; } }
    }

    internal sealed class WorkoutLog
    {
        public string Id;
        public string MemberId;
        public string TrainerId;       // null when the member logged it alone
        public string BookingId;       // the session it belongs to, if any
        public DateTime Date;
        public string Title;
        public string Notes;
        public string LoggedBy;        // "Trainer" or "Member"
        public List<ExerciseEntry> Exercises = new List<ExerciseEntry>();

        public decimal Volume { get { return Exercises.Sum(e => e.Volume); } }
    }

    internal sealed class Milestone
    {
        public string Id;
        public string MemberId;
        public DateTime Date;
        public string Title;
        public string Detail;
        public string AddedBy;         // a person's name
    }

    internal sealed class MemberStats
    {
        public int Attended;
        public int NoShows;
        public int Workouts;
        public decimal Volume;

        public string RateText
        {
            get
            {
                int total = Attended + NoShows;
                return total == 0 ? "-" : Math.Round(100m * Attended / total, 0).ToString(CultureInfo.InvariantCulture) + "%";
            }
        }
    }

    internal sealed class PersonalBest
    {
        public string Exercise;
        public decimal WeightKg;
        public int Reps;
        public DateTime Date;
    }

    // ================================================================== the store and the rules

    internal static class TrainingData
    {
        /// <summary>The clock the rules use. Tests replace it; the app uses the real time.</summary>
        public static Func<DateTime> Clock = delegate { return DateTime.Now; };

        public static readonly List<TrainerRecord> Trainers = new List<TrainerRecord>();
        /// <summary>Trainers whose account was deleted. Kept so old bookings, payments and workouts still show their name.</summary>
        public static readonly List<TrainerRecord> Retired = new List<TrainerRecord>();
        public static readonly List<BookingRecord> Bookings = new List<BookingRecord>();
        public static readonly List<SessionPayment> Payments = new List<SessionPayment>();
        public static readonly List<WorkoutLog> Workouts = new List<WorkoutLog>();
        public static readonly List<Milestone> Milestones = new List<Milestone>();

        // one-off changes to a trainer's weekly hours: key = trainer + hour, value = true (opened) or false (blocked)
        internal static readonly Dictionary<string, bool> Overrides = new Dictionary<string, bool>();

        private static int _bookingNo = 100;
        private static int _receiptNo = 500;
        private static int _workoutNo = 0;
        private static int _milestoneNo = 0;

        /// <summary>After loading from MongoDB: continue numbering after the highest saved numbers.</summary>
        internal static void SetCounters(int booking, int receipt, int workout, int milestone)
        {
            _bookingNo = Math.Max(_bookingNo, booking);
            _receiptNo = Math.Max(_receiptNo, receipt);
            _workoutNo = Math.Max(_workoutNo, workout);
            _milestoneNo = Math.Max(_milestoneNo, milestone);
        }

        public static event EventHandler Changed;

        private static void RaiseChanged()
        {
            EventHandler h = Changed;
            if (h != null)
            {
                h(null, EventArgs.Empty);
            }
        }

        static TrainingData()
        {
            Seed();
        }

        // ---------------------------------------------------------- small helpers

        public static int DayIndex(DateTime d)
        {
            return ((int)d.DayOfWeek + 6) % 7; // Monday = 0 ... Sunday = 6
        }

        public static DateTime MondayOf(DateTime d)
        {
            return d.Date.AddDays(-DayIndex(d));
        }

        private static string SlotKey(string trainerId, DateTime start)
        {
            return trainerId + "|" + start.ToString("yyyyMMddHH", CultureInfo.InvariantCulture);
        }

        /// <summary>Finds a trainer, including deleted ones (so history still shows the name).</summary>
        public static TrainerRecord FindTrainer(string id)
        {
            return Trainers.FirstOrDefault(t => t.Id == id) ?? Retired.FirstOrDefault(t => t.Id == id);
        }

        /// <summary>Finds a trainer who works here now (deleted trainers are not returned).</summary>
        public static TrainerRecord FindActiveTrainer(string id)
        {
            return Trainers.FirstOrDefault(t => t.Id == id);
        }

        public static BookingRecord FindBooking(string id)
        {
            return Bookings.FirstOrDefault(b => b.Id == id);
        }

        public static SessionPayment PaymentOf(BookingRecord b)
        {
            return Payments.FirstOrDefault(p => p.Receipt == b.PaymentReceipt);
        }

        public static string MemberName(string memberId)
        {
            Member m = MockData.Members.FirstOrDefault(x => x.Id == memberId);
            return m != null ? m.Name : memberId;
        }

        /// <summary>How many sessions this member still has booked (upcoming, or started and not marked yet).</summary>
        public static int BookedSessionCount(string memberId)
        {
            return Bookings.Count(b => b.MemberId == memberId && b.Status == BookingStatus.Booked);
        }

        /// <summary>"Carlo M." for tight spaces such as calendar cells.</summary>
        public static string ShortName(string memberId)
        {
            string[] parts = MemberName(memberId).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) { return memberId; }
            return parts.Length == 1 ? parts[0] : parts[0] + " " + parts[parts.Length - 1].Substring(0, 1) + ".";
        }

        public static string Money(decimal amount)
        {
            return PageStyle.Money(amount);
        }

        /// <summary>"4,080 kg", or "Bodyweight" for a workout without any weights.</summary>
        public static string VolumeText(decimal volume)
        {
            return volume > 0m ? volume.ToString("#,##0", CultureInfo.InvariantCulture) + " kg" : "Bodyweight";
        }

        // ---------------------------------------------------------- availability

        /// <summary>Is this hour inside the trainer's normal weekly hours?</summary>
        public static bool TemplateOpen(TrainerRecord t, DateTime start)
        {
            return start.Minute == 0 && t.WorkDays[DayIndex(start)] && start.Hour >= t.StartHour && start.Hour < t.EndHour;
        }

        /// <summary>Is this hour open for booking (weekly hours plus one-off changes), ignoring bookings and the clock?</summary>
        public static bool IsOpen(TrainerRecord t, DateTime start)
        {
            bool open;
            if (Overrides.TryGetValue(SlotKey(t.Id, start), out open))
            {
                return open;
            }
            return TemplateOpen(t, start);
        }

        /// <summary>The booking that holds this slot, if any (cancelled bookings do not hold a slot).</summary>
        public static BookingRecord ActiveBooking(string trainerId, DateTime start)
        {
            return Bookings.FirstOrDefault(b => b.TrainerId == trainerId && b.Start == start && b.Status != BookingStatus.Cancelled);
        }

        /// <summary>Open, in the future, and free: what a member can book.</summary>
        public static bool IsBookable(TrainerRecord t, DateTime start)
        {
            return start > Clock() && IsOpen(t, start) && ActiveBooking(t.Id, start) == null;
        }

        /// <summary>The trainer opens or blocks one hour (a one-off change on top of the weekly hours).</summary>
        public static bool SetOpen(TrainerRecord t, DateTime start, bool open, out string error)
        {
            error = null;
            if (start <= Clock())
            {
                error = "That time has already passed.";
                return false;
            }
            if (ActiveBooking(t.Id, start) != null)
            {
                error = "That hour has a booked session. Cancel the session first.";
                return false;
            }
            string key = SlotKey(t.Id, start);
            if (TemplateOpen(t, start) == open)
            {
                Overrides.Remove(key);
                TrainingStore.DeleteOverride(key);
            }
            else
            {
                Overrides[key] = open;
                TrainingStore.SaveOverride(key, t.Id, start, open);
            }
            RaiseChanged();
            return true;
        }

        public static void SetHours(TrainerRecord t, bool[] workDays, int startHour, int endHour)
        {
            t.WorkDays = (bool[])workDays.Clone();
            t.StartHour = startHour;
            t.EndHour = endHour;
            TrainingStore.SaveTrainer(t);
            RaiseChanged();
        }

        public static void SetFee(TrainerRecord t, decimal fee)
        {
            t.Fee = fee; // bookings already made keep the fee they were paid at
            TrainingStore.SaveTrainer(t);
            RaiseChanged();
        }

        // ---------------------------------------------------------- trainer accounts (managed by the front desk)

        /// <summary>The next trainer ID: the highest number plus one. Deleted trainers keep their ID, so it is never reused.</summary>
        public static string NextTrainerId()
        {
            int max = 0;
            foreach (TrainerRecord t in Trainers.Concat(Retired))
            {
                int n;
                if (t.Id != null && t.Id.StartsWith("TR-", StringComparison.Ordinal) &&
                    int.TryParse(t.Id.Substring(3), out n) && n > max)
                {
                    max = n;
                }
            }
            return "TR-" + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
        }

        /// <summary>Checks a trainer being added or edited. Returns an error message, or null when everything is fine.</summary>
        public static string ValidateTrainer(TrainerRecord t)
        {
            if (string.IsNullOrWhiteSpace(t.Name)) { return "Enter the trainer's full name."; }
            if (string.IsNullOrWhiteSpace(t.Specialty)) { return "Enter the trainer's specialty."; }

            string email = (t.Email ?? "").Trim();
            int at = email.IndexOf('@');
            if (at < 1 || email.IndexOf('.', at) < at + 2 || email.EndsWith(".", StringComparison.Ordinal))
            {
                return "Enter a valid email address. The trainer can sign in with it.";
            }
            if (Trainers.Any(x => x.Id != t.Id && string.Equals(x.Email, email, StringComparison.OrdinalIgnoreCase)))
            {
                return "Another trainer already uses that email.";
            }
            if (t.Fee <= 0m || t.Fee > 100000m) { return "The fee per session must be more than 0 and at most 100,000 pesos."; }
            if (!t.WorkDays.Any(d => d)) { return "Choose at least one working day."; }
            if (t.StartHour < 6 || t.EndHour > 21 || t.EndHour <= t.StartHour)
            {
                return "Working hours must be between 6:00 and 21:00, and the last hour must be after the first hour.";
            }
            return null;
        }

        /// <summary>Creates a trainer account. Returns an error message, or null when it worked.</summary>
        public static string AddTrainer(TrainerRecord t)
        {
            string error = ValidateTrainer(t);
            if (error != null) { return error; }

            t.Name = t.Name.Trim();
            t.Specialty = t.Specialty.Trim();
            t.Email = t.Email.Trim();
            Trainers.Add(t);
            TrainingStore.SaveTrainer(t);
            RaiseChanged();
            return null;
        }

        /// <summary>Saves changes to a trainer's details, fee and hours. Bookings already made keep the fee they were paid at.</summary>
        public static string UpdateTrainer(TrainerRecord t, TrainerRecord edited)
        {
            edited.Id = t.Id;
            string error = ValidateTrainer(edited);
            if (error != null) { return error; }

            t.Name = edited.Name.Trim();
            t.Specialty = edited.Specialty.Trim();
            t.Email = edited.Email.Trim();
            t.Fee = edited.Fee;
            t.WorkDays = (bool[])edited.WorkDays.Clone();
            t.StartHour = edited.StartHour;
            t.EndHour = edited.EndHour;
            TrainingStore.SaveTrainer(t);
            RaiseChanged();
            return null;
        }

        /// <summary>A trainer who still has booked sessions cannot be deleted. Returns the reason, or null when it is allowed.</summary>
        public static string WhyCannotDeleteTrainer(TrainerRecord t)
        {
            int booked = Bookings.Count(b => b.TrainerId == t.Id && b.Status == BookingStatus.Booked);
            if (booked == 0) { return null; }
            return t.Name + " still has " + booked + (booked == 1 ? " booked session." : " booked sessions.") +
                   "\nThe trainer must cancel and refund them first (Schedule, click the session, Cancel and refund), then you can delete the account.";
        }

        /// <summary>
        /// Deletes the trainer account: they disappear from the lists and from Book Trainer, and can no longer sign in.
        /// Bookings, payments and workouts are kept for the records, and the ID is never given to someone else.
        /// </summary>
        public static void DeleteTrainer(TrainerRecord t)
        {
            string id = t.Id;
            Trainers.RemoveAll(x => x.Id == id);
            t.Email = "";
            Retired.Add(t);
            TrainingStore.MarkTrainerDeleted(id);
            AccountStore.Remove(id);
            PhotoStore.Remove(id);
            RaiseChanged();
        }

        public static int OpenSlotsInWeek(TrainerRecord t, DateTime weekStart)
        {
            int count = 0;
            for (int d = 0; d < 7; d++)
            {
                for (int h = 0; h < 24; h++)
                {
                    if (IsBookable(t, weekStart.AddDays(d).AddHours(h)))
                    {
                        count++;
                    }
                }
            }
            return count;
        }

        // ---------------------------------------------------------- booking (the double-booking rule lives here)

        /// <summary>
        /// Why this member cannot book this hour with this trainer right now, or null when they can.
        /// Has no side effects. The booking screens use it to explain; TryBook uses it to enforce.
        /// </summary>
        public static string CheckBookable(string memberId, string trainerId, DateTime start)
        {
            TrainerRecord t = FindActiveTrainer(trainerId);
            Member m = MockData.Members.FirstOrDefault(x => x.Id == memberId);
            if (t == null || m == null)
            {
                return "That trainer or member could not be found.";
            }
            if (!m.IsActive)
            {
                return "Your membership has expired. Renew your plan to book a trainer.";
            }
            if (m.ValidUntil.Date < start.Date)
            {
                return "Your membership ends on " + PageStyle.Date(m.ValidUntil) + ", before this session. Renew your plan first.";
            }
            if (start <= Clock())
            {
                return "That time has already passed.";
            }
            if (start.Minute != 0 || !IsOpen(t, start))
            {
                return t.Name + " is not available at that time.";
            }
            if (ActiveBooking(t.Id, start) != null)
            {
                return "Sorry, that slot was just booked by someone else. Please pick another time.";
            }
            if (Bookings.Any(b => b.MemberId == memberId && b.Status == BookingStatus.Booked && b.Start == start))
            {
                return "You already have a session at that time with another trainer.";
            }
            return null;
        }

        /// <summary>
        /// Books one hour with a trainer and records the member's payment. Everything is checked and done in one step,
        /// so two members cannot get the same slot. Returns null and an error message when it cannot be booked.
        /// </summary>
        public static BookingRecord TryBook(string memberId, string trainerId, DateTime start, string method, out string error)
        {
            error = CheckBookable(memberId, trainerId, start);
            if (error != null)
            {
                return null;
            }
            if (string.IsNullOrEmpty(method))
            {
                error = "Choose a payment method.";
                return null;
            }
            TrainerRecord t = FindActiveTrainer(trainerId);

            _bookingNo++;
            _receiptNo++;
            var payment = new SessionPayment
            {
                Receipt = "SP-" + _receiptNo.ToString("D5", CultureInfo.InvariantCulture),
                BookingId = "B-" + _bookingNo.ToString("D5", CultureInfo.InvariantCulture),
                MemberId = memberId,
                TrainerId = trainerId,
                When = Clock(),
                Amount = t.Fee,
                Method = method,
                Status = "Paid"
            };
            var booking = new BookingRecord
            {
                Id = payment.BookingId,
                TrainerId = trainerId,
                MemberId = memberId,
                Start = start,
                Fee = t.Fee,
                Status = BookingStatus.Booked,
                PaymentReceipt = payment.Receipt
            };
            // One write saves the booking AND its payment. MongoDB refuses it if the slot was just taken.
            string saveError;
            if (!TrainingStore.InsertBooking(booking, payment, out saveError))
            {
                error = saveError;
                return null;
            }
            Payments.Add(payment);
            Bookings.Add(booking);
            RaiseChanged();
            return booking;
        }

        /// <summary>Would cancelling this booking now be refunded? Trainer: always. Member: 24 hours or more ahead.</summary>
        public static bool WouldRefund(BookingRecord b, string by)
        {
            return by == "Trainer" || (b.Start - Clock()) >= TimeSpan.FromHours(24);
        }

        public static bool Cancel(BookingRecord b, string by, out bool refunded)
        {
            refunded = false;
            if (b.Status != BookingStatus.Booked)
            {
                return false;
            }
            if (by == "Member" && b.Start <= Clock())
            {
                return false; // a session that has started cannot be cancelled by the member
            }
            refunded = WouldRefund(b, by);
            b.Status = BookingStatus.Cancelled;
            b.CancelledBy = by;
            b.Refunded = refunded;
            SessionPayment p = PaymentOf(b);
            if (p != null && refunded)
            {
                p.Status = "Refunded";
            }
            TrainingStore.SaveBooking(b);
            RaiseChanged();
            return true;
        }

        /// <summary>The trainer marks the session as attended (only once it has started).</summary>
        public static bool MarkAttended(BookingRecord b)
        {
            if (b.Status != BookingStatus.Booked || Clock() < b.Start)
            {
                return false;
            }
            b.Status = BookingStatus.Completed;
            TrainingStore.SaveBooking(b);
            RaiseChanged();
            return true;
        }

        public static bool MarkNoShow(BookingRecord b)
        {
            if (b.Status != BookingStatus.Booked || Clock() < b.Start)
            {
                return false;
            }
            b.Status = BookingStatus.NoShow;
            TrainingStore.SaveBooking(b);
            RaiseChanged();
            return true;
        }

        // ---------------------------------------------------------- status words

        /// <summary>The session status as shown in lists: Upcoming, Awaiting attendance, Completed, No-show, ...</summary>
        public static string SessionStatus(BookingRecord b)
        {
            switch (b.Status)
            {
                case BookingStatus.Booked: return b.Start > Clock() ? "Upcoming" : "Awaiting attendance";
                case BookingStatus.Completed: return "Completed";
                case BookingStatus.NoShow: return "No-show";
                default: return b.Refunded ? "Cancelled (refunded)" : "Late cancel (kept)";
            }
        }

        public static List<BookingRecord> UpcomingOf(string memberId)
        {
            DateTime now = Clock();
            return Bookings.Where(b => b.MemberId == memberId && b.Status == BookingStatus.Booked && b.Start > now).OrderBy(b => b.Start).ToList();
        }

        // ---------------------------------------------------------- trainer earnings

        private static bool IsEarned(BookingRecord b)
        {
            SessionPayment p = PaymentOf(b);
            if (p == null || p.Status != "Paid")
            {
                return false;
            }
            return b.Status == BookingStatus.Completed || b.Status == BookingStatus.NoShow ||
                   (b.Status == BookingStatus.Cancelled && !b.Refunded);
        }

        /// <summary>What the trainer earned from sessions that took place in the month of <paramref name="month"/>.</summary>
        public static decimal EarnedInMonth(string trainerId, DateTime month)
        {
            return Bookings
                .Where(b => b.TrainerId == trainerId && b.Start.Year == month.Year && b.Start.Month == month.Month && IsEarned(b))
                .Sum(b => b.Fee);
        }

        /// <summary>What the trainer earned from sessions that took place from <paramref name="from"/> until now.</summary>
        public static decimal EarnedSince(string trainerId, DateTime from)
        {
            DateTime now = Clock();
            return Bookings.Where(b => b.TrainerId == trainerId && b.Start >= from && b.Start <= now && IsEarned(b)).Sum(b => b.Fee);
        }

        public static int CompletedSince(string trainerId, DateTime from)
        {
            DateTime now = Clock();
            return Bookings.Count(b => b.TrainerId == trainerId && b.Status == BookingStatus.Completed && b.Start >= from && b.Start <= now);
        }

        public static int CompletedInMonth(string trainerId, DateTime month)
        {
            return Bookings.Count(b => b.TrainerId == trainerId && b.Status == BookingStatus.Completed &&
                                       b.Start.Year == month.Year && b.Start.Month == month.Month);
        }

        /// <summary>Paid by members but not yet earned: sessions still to be held (or still to be marked).</summary>
        public static decimal Held(string trainerId)
        {
            return Bookings.Where(b => b.TrainerId == trainerId && b.Status == BookingStatus.Booked).Sum(b => b.Fee);
        }

        public static decimal RefundedTotal(string trainerId)
        {
            return Payments.Where(p => p.TrainerId == trainerId && p.Status == "Refunded").Sum(p => p.Amount);
        }

        public static int AwaitingAttendance(string trainerId)
        {
            DateTime now = Clock();
            return Bookings.Count(b => b.TrainerId == trainerId && b.Status == BookingStatus.Booked && b.Start <= now);
        }

        // ---------------------------------------------------------- workouts and progress

        public static WorkoutLog AddWorkout(WorkoutLog log)
        {
            _workoutNo++;
            log.Id = "W-" + _workoutNo.ToString("D5", CultureInfo.InvariantCulture);
            Workouts.Add(log);
            TrainingStore.SaveWorkout(log);
            RaiseChanged();
            return log;
        }

        public static Milestone AddMilestone(string memberId, string title, string detail, DateTime date, string addedBy)
        {
            _milestoneNo++;
            var m = new Milestone
            {
                Id = "M-" + _milestoneNo.ToString("D5", CultureInfo.InvariantCulture),
                MemberId = memberId,
                Title = title,
                Detail = detail,
                Date = date.Date,
                AddedBy = addedBy
            };
            Milestones.Add(m);
            TrainingStore.SaveMilestone(m);
            RaiseChanged();
            return m;
        }

        public static bool HasWorkout(BookingRecord b)
        {
            return Workouts.Any(w => w.BookingId == b.Id);
        }

        /// <summary>Completed sessions of this member with this trainer that have no workout logged yet.</summary>
        public static List<BookingRecord> UnloggedSessions(string memberId, string trainerId)
        {
            return Bookings
                .Where(b => b.MemberId == memberId && b.TrainerId == trainerId && b.Status == BookingStatus.Completed && !HasWorkout(b))
                .OrderByDescending(b => b.Start).ToList();
        }

        public static MemberStats StatsFor(string memberId)
        {
            return new MemberStats
            {
                Attended = Bookings.Count(b => b.MemberId == memberId && b.Status == BookingStatus.Completed),
                NoShows = Bookings.Count(b => b.MemberId == memberId && b.Status == BookingStatus.NoShow),
                Workouts = Workouts.Count(w => w.MemberId == memberId),
                Volume = Workouts.Where(w => w.MemberId == memberId).Sum(w => w.Volume)
            };
        }

        /// <summary>The heaviest lift (then most reps) for every exercise the member has logged.</summary>
        public static List<PersonalBest> PersonalBests(string memberId)
        {
            var best = new Dictionary<string, PersonalBest>(StringComparer.OrdinalIgnoreCase);
            foreach (WorkoutLog w in Workouts.Where(x => x.MemberId == memberId).OrderBy(x => x.Date))
            {
                foreach (ExerciseEntry e in w.Exercises)
                {
                    PersonalBest current;
                    bool better = !best.TryGetValue(e.Name, out current) ||
                                  e.WeightKg > current.WeightKg ||
                                  (e.WeightKg == current.WeightKg && e.Reps > current.Reps);
                    if (better)
                    {
                        best[e.Name] = new PersonalBest { Exercise = e.Name, WeightKg = e.WeightKg, Reps = e.Reps, Date = w.Date };
                    }
                }
            }
            return best.Values.OrderBy(b => b.Exercise).ToList();
        }

        // ---------------------------------------------------------- sample data

        private static TrainerRecord SeedTrainer(string id, string name, string specialty, string email, decimal fee,
                                                 string days, int startHour, int endHour)
        {
            var t = new TrainerRecord { Id = id, Name = name, Specialty = specialty, Email = email, Fee = fee, StartHour = startHour, EndHour = endHour };
            for (int i = 0; i < 7; i++)
            {
                t.WorkDays[i] = days.IndexOf("MTWRFSU"[i]) >= 0;
            }
            Trainers.Add(t);
            return t;
        }

        /// <summary>The three default trainers. They are saved to MongoDB the first time and loaded from there afterwards.</summary>
        private static void Seed()
        {
            SeedTrainer("TR-0001", "Ana Reyes", "Strength and conditioning", "trainer@fitdesk.com", 600m, "MTWRFS", 8, 17);
            SeedTrainer("TR-0002", "Marco Villar", "Boxing and cardio", "marco.villar@fitdesk.com", 700m, "MTWRF", 10, 19);
            SeedTrainer("TR-0003", "Pia Domingo", "Yoga and mobility", "pia.domingo@fitdesk.com", 550m, "TWRFSU", 7, 15);
        }
    }

    // ================================================================== trainer sign-in

    internal static class TrainerDirectory
    {
        /// <summary>Finds a trainer by ID or email.</summary>
        public static TrainerRecord Find(string idOrEmail)
        {
            string key = (idOrEmail ?? "").Trim();
            if (key.Length == 0)
            {
                return null;
            }
            return TrainingData.Trainers.FirstOrDefault(t =>
                string.Equals(t.Id, key, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Email, key, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>DEMO ONLY: every trainer signs in with the password trainer123 (replace with real accounts).</summary>
        public static bool Validate(string idOrEmail, string password)
        {
            return password == "trainer123" && Find(idOrEmail) != null;
        }
    }
}