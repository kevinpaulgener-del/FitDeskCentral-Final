// FitDesk Central - MongoDB storage for trainers, bookings (with their payment), workouts and milestones.
//
// Same idea as DataStore: the lists in TrainingData stay in memory so every screen works as before.
//  - LoadAll() fills them from MongoDB once at startup.
//  - Save... methods write each change straight after it happens.
//
// Collections: trainers, overrides, bookings (the session payment is embedded in its booking, so a booking
// and its payment are saved together in ONE write), workouts (exercises embedded), milestones.
//
// No double booking: two unique "partial" indexes on bookings. A booking has holdsSlot = true while it is
// Booked, Completed or NoShow; Cancelled sets it to false, which frees the slot. MongoDB then refuses a second
// active booking for the same trainer+hour, or the same member+hour, even if two PCs try at the same moment.

#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FitDeskCentral.Pages;
using MongoDB.Bson;
using MongoDB.Driver;

namespace FitDeskCentral.Training
{
    internal static class TrainingStore
    {
        private static IMongoCollection<BsonDocument> Col(string name)
        {
            return Db.Database.GetCollection<BsonDocument>(name);
        }

        private static FilterDefinition<BsonDocument> All { get { return FilterDefinition<BsonDocument>.Empty; } }

        private static FilterDefinition<BsonDocument> ById(string id)
        {
            return Builders<BsonDocument>.Filter.Eq("_id", id);
        }

        // ------------------------------------------------------------ startup

        public static void LoadAll()
        {
            EnsureIndexes();

            // ---- trainers (the three default trainers are saved the first time)
            List<BsonDocument> trainerDocs = Col("trainers").Find(All).ToList();
            if (trainerDocs.Count == 0)
            {
                foreach (TrainerRecord t in TrainingData.Trainers) { UpsertTrainer(t); }
            }
            else
            {
                TrainingData.Trainers.Clear();
                TrainingData.Retired.Clear();
                foreach (BsonDocument d in trainerDocs.OrderBy(x => x["_id"].AsString))
                {
                    TrainerRecord t = TrainerFromDoc(d);
                    if (d.GetValue("deleted", false).ToBoolean()) { TrainingData.Retired.Add(t); }   // deleted: kept for history only
                    else { TrainingData.Trainers.Add(t); }
                }
            }

            // ---- one-off opened or blocked hours
            TrainingData.Overrides.Clear();
            foreach (BsonDocument d in Col("overrides").Find(All).ToList())
            {
                TrainingData.Overrides[d["_id"].AsString] = d["open"].ToBoolean();
            }

            // ---- bookings and their payments
            TrainingData.Bookings.Clear();
            TrainingData.Payments.Clear();
            foreach (BsonDocument d in Col("bookings").Find(All).ToList())
            {
                BookingRecord b = BookingFromDoc(d);
                TrainingData.Bookings.Add(b);
                BsonValue pv;
                if (d.TryGetValue("payment", out pv) && pv.IsBsonDocument)
                {
                    TrainingData.Payments.Add(PaymentFromDoc(pv.AsBsonDocument, b));
                }
            }

            // ---- workouts and milestones
            TrainingData.Workouts.Clear();
            foreach (BsonDocument d in Col("workouts").Find(All).ToList()) { TrainingData.Workouts.Add(WorkoutFromDoc(d)); }
            TrainingData.Milestones.Clear();
            foreach (BsonDocument d in Col("milestones").Find(All).ToList()) { TrainingData.Milestones.Add(MilestoneFromDoc(d)); }

            // ---- the next numbers continue after the highest saved ones
            TrainingData.SetCounters(
                MaxNo(TrainingData.Bookings.Select(b => b.Id), "B-"),
                MaxNo(TrainingData.Payments.Select(p => p.Receipt), "SP-"),
                MaxNo(TrainingData.Workouts.Select(w => w.Id), "W-"),
                MaxNo(TrainingData.Milestones.Select(m => m.Id), "M-"));
        }

        private static void EnsureIndexes()
        {
            var keys = Builders<BsonDocument>.IndexKeys;

            // the two "no double booking" rules (only bookings that hold a slot count)
            Col("bookings").Indexes.CreateOne(new CreateIndexModel<BsonDocument>(
                keys.Ascending("trainerId").Ascending("start"),
                new CreateIndexOptions<BsonDocument>
                {
                    Name = "one_active_booking_per_trainer_hour",
                    Unique = true,
                    PartialFilterExpression = new BsonDocument("holdsSlot", true)
                }));
            Col("bookings").Indexes.CreateOne(new CreateIndexModel<BsonDocument>(
                keys.Ascending("memberId").Ascending("start"),
                new CreateIndexOptions<BsonDocument>
                {
                    Name = "one_active_session_per_member_hour",
                    Unique = true,
                    PartialFilterExpression = new BsonDocument("holdsSlot", true)
                }));

            // lookups by member
            Col("workouts").Indexes.CreateOne(new CreateIndexModel<BsonDocument>(keys.Ascending("memberId").Descending("date")));
            Col("milestones").Indexes.CreateOne(new CreateIndexModel<BsonDocument>(keys.Ascending("memberId").Descending("date")));
        }

        private static int MaxNo(IEnumerable<string> ids, string prefix)
        {
            int max = 0;
            foreach (string id in ids)
            {
                int n;
                if (id != null && id.StartsWith(prefix, StringComparison.Ordinal) &&
                    int.TryParse(id.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > max)
                {
                    max = n;
                }
            }
            return max;
        }

        // ------------------------------------------------------------ saving

        /// <summary>
        /// Saves a new booking together with its payment in one write. Returns false and a message when
        /// the slot was taken at the same moment by someone else (duplicate key) or the save failed.
        /// </summary>
        public static bool InsertBooking(BookingRecord b, SessionPayment p, out string error)
        {
            error = null;
            if (!DataStore.Online) { return true; }
            try
            {
                Col("bookings").InsertOne(BookingDoc(b, p));
                return true;
            }
            catch (MongoWriteException ex)
            {
                if (ex.WriteError != null && ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
                {
                    error = "Sorry, that slot was just booked by someone else. Please pick another time.";
                }
                else
                {
                    error = "The booking could not be saved: " + ex.Message;
                }
                return false;
            }
            catch (Exception ex)
            {
                error = "The booking could not be saved: " + ex.Message;
                return false;
            }
        }

        /// <summary>Saves a changed booking (cancel, attended, no-show) with its payment status.</summary>
        public static void SaveBooking(BookingRecord b)
        {
            if (!DataStore.Online) { return; }
            try
            {
                Col("bookings").ReplaceOne(ById(b.Id), BookingDoc(b, TrainingData.PaymentOf(b)), new ReplaceOptions { IsUpsert = true });
            }
            catch (Exception ex) { DataStore.Warn(ex); }
        }

        public static void SaveTrainer(TrainerRecord t)
        {
            if (!DataStore.Online) { return; }
            try { UpsertTrainer(t); }
            catch (Exception ex) { DataStore.Warn(ex); }
        }

        /// <summary>A deleted trainer stays in the database as "deleted" (history and the ID are kept); the email is erased.</summary>
        public static void MarkTrainerDeleted(string trainerId)
        {
            if (!DataStore.Online) { return; }
            try
            {
                var update = Builders<BsonDocument>.Update
                    .Set("deleted", true)
                    .Set("deletedAt", new BsonDateTime(DateTime.UtcNow))
                    .Unset("email");
                Col("trainers").UpdateOne(ById(trainerId), update);
            }
            catch (Exception ex) { DataStore.Warn(ex); }
        }

        public static void SaveOverride(string key, string trainerId, DateTime hour, bool open)
        {
            if (!DataStore.Online) { return; }
            try
            {
                var doc = new BsonDocument
                {
                    { "_id", key },
                    { "trainerId", trainerId },
                    { "hour", DataStore.Instant(hour) },
                    { "open", open }
                };
                Col("overrides").ReplaceOne(ById(key), doc, new ReplaceOptions { IsUpsert = true });
            }
            catch (Exception ex) { DataStore.Warn(ex); }
        }

        public static void DeleteOverride(string key)
        {
            if (!DataStore.Online) { return; }
            try { Col("overrides").DeleteOne(ById(key)); }
            catch (Exception ex) { DataStore.Warn(ex); }
        }

        public static void SaveWorkout(WorkoutLog w)
        {
            if (!DataStore.Online) { return; }
            try
            {
                var exercises = new BsonArray();
                foreach (ExerciseEntry e in w.Exercises)
                {
                    exercises.Add(new BsonDocument
                    {
                        { "name", e.Name ?? "" },
                        { "sets", e.Sets },
                        { "reps", e.Reps },
                        { "weightKg", new BsonDecimal128(e.WeightKg) }
                    });
                }
                var doc = new BsonDocument
                {
                    { "_id", w.Id },
                    { "memberId", w.MemberId },
                    { "trainerId", w.TrainerId == null ? (BsonValue)BsonNull.Value : w.TrainerId },
                    { "bookingId", w.BookingId == null ? (BsonValue)BsonNull.Value : w.BookingId },
                    { "date", DataStore.CalendarDate(w.Date) },
                    { "title", w.Title ?? "" },
                    { "notes", w.Notes ?? "" },
                    { "loggedBy", w.LoggedBy ?? "" },
                    { "exercises", exercises }
                };
                Col("workouts").ReplaceOne(ById(w.Id), doc, new ReplaceOptions { IsUpsert = true });
            }
            catch (Exception ex) { DataStore.Warn(ex); }
        }

        public static void SaveMilestone(Milestone m)
        {
            if (!DataStore.Online) { return; }
            try
            {
                var doc = new BsonDocument
                {
                    { "_id", m.Id },
                    { "memberId", m.MemberId },
                    { "date", DataStore.CalendarDate(m.Date) },
                    { "title", m.Title ?? "" },
                    { "detail", m.Detail ?? "" },
                    { "addedBy", m.AddedBy ?? "" }
                };
                Col("milestones").ReplaceOne(ById(m.Id), doc, new ReplaceOptions { IsUpsert = true });
            }
            catch (Exception ex) { DataStore.Warn(ex); }
        }

        // ------------------------------------------------------------ documents

        private static void UpsertTrainer(TrainerRecord t)
        {
            var days = new BsonArray();
            for (int i = 0; i < 7; i++) { days.Add(t.WorkDays[i]); }
            var doc = new BsonDocument
            {
                { "_id", t.Id },
                { "name", t.Name ?? "" },
                { "specialty", t.Specialty ?? "" },
                { "email", t.Email ?? "" },
                { "fee", new BsonDecimal128(t.Fee) },
                { "workDays", days },                       // Monday first
                { "startHour", t.StartHour },
                { "endHour", t.EndHour }
            };
            Col("trainers").ReplaceOne(ById(t.Id), doc, new ReplaceOptions { IsUpsert = true });
        }

        private static BsonDocument BookingDoc(BookingRecord b, SessionPayment p)
        {
            var doc = new BsonDocument
            {
                { "_id", b.Id },
                { "trainerId", b.TrainerId },
                { "memberId", b.MemberId },
                { "start", DataStore.Instant(b.Start) },
                { "fee", new BsonDecimal128(b.Fee) },
                { "status", b.Status.ToString() },          // Booked, Completed, NoShow or Cancelled
                { "refunded", b.Refunded },
                { "cancelledBy", b.CancelledBy == null ? (BsonValue)BsonNull.Value : b.CancelledBy },
                { "paymentReceipt", b.PaymentReceipt ?? "" },
                { "holdsSlot", b.Status != BookingStatus.Cancelled }
            };
            if (p != null)
            {
                doc["payment"] = new BsonDocument
                {
                    { "receipt", p.Receipt },
                    { "when", DataStore.Instant(p.When) },
                    { "amount", new BsonDecimal128(p.Amount) },
                    { "method", p.Method ?? "" },
                    { "status", p.Status ?? "Paid" }         // Paid or Refunded
                };
            }
            return doc;
        }

        private static string Str(BsonDocument d, string name)
        {
            BsonValue v;
            return d.TryGetValue(name, out v) && v.IsString ? v.AsString : null;
        }

        private static TrainerRecord TrainerFromDoc(BsonDocument d)
        {
            var t = new TrainerRecord
            {
                Id = d["_id"].AsString,
                Name = Str(d, "name") ?? "",
                Specialty = Str(d, "specialty") ?? "",
                Email = Str(d, "email") ?? "",
                Fee = d["fee"].ToDecimal(),
                StartHour = d["startHour"].ToInt32(),
                EndHour = d["endHour"].ToInt32()
            };
            BsonArray days = d["workDays"].AsBsonArray;
            for (int i = 0; i < 7 && i < days.Count; i++) { t.WorkDays[i] = days[i].ToBoolean(); }
            return t;
        }

        private static BookingRecord BookingFromDoc(BsonDocument d)
        {
            return new BookingRecord
            {
                Id = d["_id"].AsString,
                TrainerId = d["trainerId"].AsString,
                MemberId = d["memberId"].AsString,
                Start = DataStore.FromInstant(d["start"]),
                Fee = d["fee"].ToDecimal(),
                Status = (BookingStatus)Enum.Parse(typeof(BookingStatus), d["status"].AsString),
                Refunded = d.GetValue("refunded", false).ToBoolean(),
                CancelledBy = Str(d, "cancelledBy"),
                PaymentReceipt = Str(d, "paymentReceipt")
            };
        }

        private static SessionPayment PaymentFromDoc(BsonDocument d, BookingRecord b)
        {
            return new SessionPayment
            {
                Receipt = d["receipt"].AsString,
                BookingId = b.Id,
                MemberId = b.MemberId,
                TrainerId = b.TrainerId,
                When = DataStore.FromInstant(d["when"]),
                Amount = d["amount"].ToDecimal(),
                Method = Str(d, "method") ?? "",
                Status = Str(d, "status") ?? "Paid"
            };
        }

        private static WorkoutLog WorkoutFromDoc(BsonDocument d)
        {
            var w = new WorkoutLog
            {
                Id = d["_id"].AsString,
                MemberId = d["memberId"].AsString,
                TrainerId = Str(d, "trainerId"),
                BookingId = Str(d, "bookingId"),
                Date = DataStore.FromCalendarDate(d["date"]),
                Title = Str(d, "title") ?? "",
                Notes = Str(d, "notes") ?? "",
                LoggedBy = Str(d, "loggedBy") ?? ""
            };
            BsonValue ev;
            if (d.TryGetValue("exercises", out ev) && ev.IsBsonArray)
            {
                foreach (BsonValue x in ev.AsBsonArray)
                {
                    BsonDocument e = x.AsBsonDocument;
                    w.Exercises.Add(new ExerciseEntry
                    {
                        Name = Str(e, "name") ?? "",
                        Sets = e["sets"].ToInt32(),
                        Reps = e["reps"].ToInt32(),
                        WeightKg = e["weightKg"].ToDecimal()
                    });
                }
            }
            return w;
        }

        private static Milestone MilestoneFromDoc(BsonDocument d)
        {
            return new Milestone
            {
                Id = d["_id"].AsString,
                MemberId = d["memberId"].AsString,
                Date = DataStore.FromCalendarDate(d["date"]),
                Title = Str(d, "title") ?? "",
                Detail = Str(d, "detail") ?? "",
                AddedBy = Str(d, "addedBy") ?? ""
            };
        }
    }
}
