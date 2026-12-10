# FitDeskCentral-Final
# FitDesk Central
## Members
- Gener, Kevin Paul A
- Castillo, John Rome
- Dacquel, Jaycee
- Maluenda Jonathan

**A Windows desktop system for running a gym: member check-in, memberships and billing, personal-trainer booking, workout tracking, and digital ID cards. Data is stored in MongoDB.**

FitDesk Central is a student project built with C# (Windows Forms) and MongoDB for a gym in the Philippines. Amounts are in Philippine pesos and times are in UTC+8.

> **Project status: working prototype.** It is built for learning and demonstration. Read [Known limitations](#known-limitations) before using it with real members' data.

<!-- Add screenshots here, for example: ![Check-in Control Center](docs/screenshots/checkin.png) -->

---

## Table of contents

- [Why it was made](#why-it-was-made)
- [Who uses it](#who-uses-it)
- [Features](#features)
- [Business rules](#business-rules)
- [Technology](#technology)
- [Getting started](#getting-started)
- [Demo accounts](#demo-accounts)
- [Project structure](#project-structure)
- [Database](#database)
- [Security notes](#security-notes)
- [Testing](#testing)
- [Known limitations](#known-limitations)
- [Authors](#authors)

---

## Why it was made

Many gyms still run on paper logs, plastic membership cards, scattered spreadsheets and staff memory. That causes real problems:

- **Missed renewals:** nobody follows up when a membership is about to expire.
- **Slow gate checks:** staff look people up by hand, and there is no record of who entered and when.
- **Trainer double bookings:** two members book the same trainer at the same hour.
- **Payment and refund confusion:** it is unclear who paid whom and what was refunded.
- **No live picture of the gym:** staff cannot tell how many people are inside.
- **Lost progress:** workouts, attendance and personal bests are not tracked anywhere.

FitDesk Central replaces all of this with one system, so members, trainers and front desk staff share the same up-to-date records.

## Who uses it

Each person gets their own window after signing in.

| Role | Signs in with | What they get |
|---|---|---|
| **Member** | Member ID (like `FD-004218`) or email | Digital ID card, plan and payments, trainer booking, workouts and progress |
| **Trainer** | Trainer ID (like `TR-0001`) or email | Weekly schedule, clients, earnings, ID card |
| **Front desk staff** | Staff username | Check-in Control Center: check-in, members, billing, plans, trainers |

## Features

### Front desk (Check-in Control Center)

- **Check-in:** type or scan (barcode) a member ID, or search by name or phone number. The result is a green **ACCESS GRANTED** or a red **ACCESS DENIED** card.
- **Renew plan at desk** and **Manager override** from the denied card.
- **Live capacity** against a capacity of 200, with the day's peak (there is no check-out, so the count is the check-ins of the last 2 hours).
- **Audit log** of every check-in, saved in the database, with an **Undo** button for a check-in made for the wrong member (the entry is marked as voided, not erased).
- **Members:** search, filter by status (Active, Expiring soon, Expired), add, edit, renew, **delete** an account, and **view the member's ID card** with buttons to copy the ID and the verification code.
- **Billing:** collected today and this month, transactions, renewals due, and a ready-to-send reminder message copied to the clipboard.
- **Plans:** plan catalogue, edit prices and benefits, hide or show a plan, plus the most popular plan and monthly recurring revenue.
- **Trainers:** list of trainers and their IDs, **add** and **delete** trainer accounts, edit fee and working hours, view the trainer's ID card.
- **ID photos:** only front desk staff can set or remove the picture on a member's or trainer's ID card.

### Member

- **My Card:** digital ID card (front and back) with a scannable Code 39 barcode, the status (Active, Expiring soon, Expired) and a verification code that can be copied.
- **My Plan, Payments and Account:** see and renew the plan, pay online (payments are recorded), and edit contact details.
- **Book Trainer:** a live week calendar (Free, Taken, Busy with another trainer, your own session), book and pay, and cancel with the refund rule shown.
- **My Workouts:** log workouts with an exercise picker (body area, muscle group, exercise, quick sets such as 3 x 12) and a **Remove** button for a wrong entry.
- **Progress:** sessions attended, attendance rate, total volume, personal bests and milestones.
- **Trainer Payments:** what was paid to each trainer, with refunded totals.

### Trainer

- **Schedule:** week calendar from 6 AM to 9 PM. Open or block hours, mark sessions attended or no-show, cancel and refund, and log a workout.
- **Clients:** each client's progress, workouts, attendance, personal bests and milestones.
- **Earnings:** earned in the last 30 days, fees held for future sessions, refunds, and the fee for new bookings.
- **My ID:** the trainer's ID card with a copyable verification code.

### Accounts and passwords

- Member and trainer passwords are **hashed** (PBKDF2-SHA256 with a random salt). Five wrong passwords lock the account for 15 minutes.
- **Forgot password:** a member or trainer enters their ID, the **verification code printed on the back of their ID card**, and a new password. Five wrong codes lock the reset for 15 minutes.

## Business rules

- **Membership status** is worked out from the valid-until date and is never stored: Active (today or later), Expiring soon (7 days or fewer left), Expired (date has passed).
- **Renewal:** a member who is still active keeps the days already paid (new end date = current end date plus the plan period). A lapsed member starts from today.
- **Plans** are Silver or Gold, each Monthly (1), Quarterly (3) or Annual (12 months). A hidden plan cannot be sold but members keep it, and at least one plan must stay on sale. A payment keeps the price it was paid at.
- **No double booking:** a trainer has at most one active booking per hour, and a member has at most one active session per hour. This is enforced by MongoDB with unique partial indexes, so two people cannot take the same slot.
- **Booking and its payment** are saved together in one document.
- **Refunds:** a member who cancels 24 hours or more before the start is fully refunded. A later cancellation is not refunded. A trainer's cancellation is always refunded. A session that has started cannot be cancelled.
- **Attendance:** a session can be marked attended or no-show only after it has started.
- Only members with an active membership can book, and the plan must still run on the session day.
- **Deleting** a member or trainer is blocked while they still have booked sessions. History (payments, bookings, workouts) is kept, and a deleted ID is never reused.

## Technology

| Part | Choice |
|---|---|
| Language and UI | C#, Windows Forms (.NET 10, `net10.0-windows`) |
| Database | MongoDB Community Server |
| Database driver | [MongoDB.Driver](https://www.nuget.org/packages/MongoDB.Driver) (NuGet) |
| Tools | Visual Studio, MongoDB Compass, mongosh |

## Getting started

### 1. Install

1. [Visual Studio](https://visualstudio.microsoft.com/) with the **.NET desktop development** workload and the **.NET 10 SDK**.
2. [MongoDB Community Server](https://www.mongodb.com/try/download/community). Optionally also MongoDB Compass and mongosh.

### 2. Start MongoDB

Make sure MongoDB is running on `localhost:27017`. If you start it by hand:

```
mongod --dbpath C:\data\db
```

### 3. Load the starting data

The app needs the plan catalogue to start. Load it with the seed script (safe to run again):

```
mongosh "mongodb://localhost:27017/?directConnection=true" database/seed.js
```

This creates the 6 plans and, optionally, 12 sample members (set `SEED_SAMPLE_MEMBERS = false` at the top of the file for none). The three trainers, the accounts and everything else are created by the app the first time it runs.

### 4. Run the app

1. Open the solution in Visual Studio. NuGet restores `MongoDB.Driver` automatically.
2. Press **F5**.
3. Sign in with a [demo account](#demo-accounts).

If the app says it cannot reach the database, check that MongoDB is running. The connection string is in `Db.cs`:

```csharp
private const string ConnectionString = "mongodb://localhost:27017/?directConnection=true&serverSelectionTimeoutMS=3000";
```

## Demo accounts

These are starting accounts for demonstration only.

| Role | Sign in with | Starting password |
|---|---|---|
| Member | `FD-004218` | `member123` |
| Trainer | `TR-0001` (Ana Reyes), `TR-0002` (Marco Villar), `TR-0003` (Pia Domingo) | `trainer123` |
| Front desk staff | `lea.cruz` | `desk123` |

Members and trainers can change their password with **Forgot password** and the verification code on the back of their ID card. A new member or trainer gets the starting password until they do. The front desk password is still fixed in the code (see [Security notes](#security-notes)).

## Project structure

```
FitDeskCentral/
├── Program.cs               Starts the app and loads data from MongoDB
├── Db.cs                    MongoDB connection
├── DataStore.cs             Loads and saves members, plans, payments and check-ins
├── TrainingStore.cs         Loads and saves trainers, bookings, workouts and milestones
├── Accounts.cs              Hashed passwords, lockout, verification codes
├── PhotoStore.cs            ID card photos
├── Models.cs                Member model and the front desk demo login
├── Theme.cs                 Colours, fonts and shared controls
├── Loginform.cs             Sign-in screen and Forgot password link
├── ForgotPassword.cs        Forgot password dialog
├── Checkinform.cs           Front desk window and Check-in page
├── MembersBillingPages.cs   Members, Billing and Plans pages and the membership rules
├── TrainersPage.cs          Front desk Trainers page
├── MemberPortal.cs          Member window and the digital card
├── MemberTraining.cs        Member training pages (booking, workouts, progress)
├── TrainerPortal.cs         Trainer window
├── TrainingData.cs          Training rules: booking, refunds, attendance, trainers
├── TrainingUI.cs            Week calendar, progress view, workout dialog
├── ExerciseCatalog.cs       Exercise names for the workout picker
├── IdCards.cs               ID card design (front and back) and ID dialogs
└── database/
    └── seed.js              Starting plans and sample members
```

The business rules are kept in `PageData` (membership and billing) and `TrainingData` (training). The screens only show data and call these rules.

## Database

The database is named `fitdesk`. The app keeps its lists in memory for fast screens and writes every change to MongoDB straight away.

| Collection | Holds |
|---|---|
| `members` | ID, name, phone, email, plan, valid-until date (deleted members are kept, marked `deleted`) |
| `plans` | Name, tier, months, price (exact decimal), benefits, on sale or hidden |
| `membership_payments` | Receipt, member, plan, amount, method, status |
| `checkins` | Time, member, Granted or Denied, reason, gate (undone check-ins are marked `voided`) |
| `trainers` | Name, specialty, fee, working days, start and end hour |
| `overrides` | One-off opened or blocked hours |
| `bookings` | Trainer, member, start, fee, status, refund details, with the session payment inside the same document |
| `workouts` | Workout logs with their exercises |
| `milestones` | Member achievements |
| `accounts` | Password hash, salt, verification code and lockout counters |
| `photos` | ID card photos (240 x 300 JPEG) |

Design choices:

- **Money is stored as exact decimals** (`Decimal128`), never floating point.
- **Calendar dates** such as the valid-until date are stored at 00:00 UTC so they never shift by a day. Moments such as a booking start are stored as UTC and shown in local time.
- A booking holds `holdsSlot: true` while it is active. Two **unique partial indexes** on `{ trainerId, start }` and `{ memberId, start }` (filtered on `holdsSlot: true`) stop double booking, even for two computers at the same moment.

## Security notes

- Member and trainer passwords are stored only as salted PBKDF2 hashes. The verification code is stored as readable text on purpose, because the ID card has to show it. Anyone who sees the card has the code, so keep ID cards private. Lockouts limit guessing.
- **Front desk sign-in is still a demo login** fixed in `Models.cs` (`lea.cruz` / `desk123`). Real hashed staff accounts are not built yet. Change this before any real use.
- The database connection has **no username or password** and the connection string is in the source. For real use, turn on MongoDB authentication, use a least-privilege database user, and keep the connection string out of Git (a config file listed in `.gitignore`, or an environment variable).
- Photo changes, deletions and the verification code view are limited to the front desk by the screens, not by the database. The database does not check who makes a change.
- Member data and fitness data are personal information. In the Philippines the Data Privacy Act applies. This is not legal advice.

## Testing

A black-box test case workbook (69 cases for login, forgot password, check-in, trainer booking and the workout log) is provided in `FitDesk_Central_Test_Cases.xlsx`. The expected results are written from the rules above. Actual results are recorded by the testers.

## Known limitations

- Online payments (GCash, Maya, cards) are **recorded only**. Nobody is charged.
- Reminders are copied to the clipboard for pasting. Nothing is sent automatically.
- A membership renewal saves the payment and the new date as two writes. Making it one atomic step needs a MongoDB replica set, which is not set up.
- Receipt, booking and member numbers are counted by the app. This is fine on one PC. With several PCs they should come from counters stored in MongoDB.
- Screens do not refresh live between several computers.
- The audit log and the ID photo changes record the actor as "Front desk" until staff have their own accounts.
- There is no way yet to reissue a lost ID (a new verification code) or to restore a deleted member.
- Windows only.



## License

No license has been chosen yet. Add a `LICENSE` file to say how others may use this project.
