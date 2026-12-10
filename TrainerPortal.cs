// FitDesk Central - the trainer's window: Schedule (interactive calendar), Clients (workouts and progress), Earnings.
//
// Needs: TrainingData.cs, TrainingUI.cs, MembersBillingPages.cs and Models.cs.
// Hook it into the login (after the Trainer role's password check succeeded):
//     var f = new FitDeskCentral.Training.TrainerPortalForm(FitDeskCentral.Training.TrainerDirectory.Find(userText));
// (Loginform.cs already does this for you.)

#nullable disable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using FitDeskCentral.Pages;

namespace FitDeskCentral.Training
{
    // ================================================================== dialogs

    /// <summary>The trainer sets the weekly working days and hours that members can book.</summary>
    internal sealed class HoursDialog : Form
    {
        private readonly TrainerRecord _trainer;
        private readonly CheckBox[] _days = new CheckBox[7];
        private readonly NumericUpDown _from, _until;
        private readonly Label _error;

        public HoursDialog(TrainerRecord trainer)
        {
            _trainer = trainer;
            DialogKit.Prepare(this, "My hours");

            int pad = PageStyle.S(28), w = PageStyle.S(420), y = pad;
            DialogKit.Title(this, "MY WORKING HOURS", pad, y, w);
            y += PageStyle.S(52);

            Controls.Add(DialogKit.Caption("Days you take sessions", pad, y, w));
            y += PageStyle.S(26);
            string[] names = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
            int cw = w / 4;
            for (int i = 0; i < 7; i++)
            {
                _days[i] = new CheckBox
                {
                    Text = names[i],
                    AutoSize = false,
                    Size = new Size(cw - PageStyle.S(4), PageStyle.S(28)),
                    Location = new Point(pad + (i % 4) * cw, y + (i / 4) * PageStyle.S(32)),
                    Font = PageStyle.Body(14),
                    Checked = trainer.WorkDays[i],
                    BackColor = Color.White,
                    Cursor = Cursors.Hand
                };
                Controls.Add(_days[i]);
            }
            y += PageStyle.S(32) * 2 + PageStyle.S(10);

            int half = (w - PageStyle.S(16)) / 2;
            Controls.Add(DialogKit.Caption("First session starts at", pad, y, half));
            Controls.Add(DialogKit.Caption("Last session ends at", pad + half + PageStyle.S(16), y, half));
            y += PageStyle.S(24);
            _from = new NumericUpDown { Minimum = 6, Maximum = 20, Value = Math.Max(6, Math.Min(20, trainer.StartHour)), Font = PageStyle.Body(15), Location = new Point(pad, y), Width = half };
            _until = new NumericUpDown { Minimum = 7, Maximum = 21, Value = Math.Max(7, Math.Min(21, trainer.EndHour)), Font = PageStyle.Body(15), Location = new Point(pad + half + PageStyle.S(16), y), Width = half };
            Controls.Add(_from);
            Controls.Add(_until);
            y += _from.Height + PageStyle.S(6);

            Label hint = PageStyle.MakeLabel("Hours use a 24-hour clock (for example 17 = 5 PM). Sessions are one hour. Sessions already booked are not affected.",
                PageStyle.Body(12), PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            hint.SetBounds(pad, y, w, PageStyle.S(40));
            Controls.Add(hint);
            y += PageStyle.S(44);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y += PageStyle.S(30);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton("Save hours", true);
            int bw = (w - PageStyle.S(12)) / 2;
            cancel.SetBounds(pad, y, bw, PageStyle.S(48));
            save.SetBounds(pad + bw + PageStyle.S(12), y, bw, PageStyle.S(48));
            save.Click += SaveClicked;
            Controls.Add(cancel);
            Controls.Add(save);
            y += PageStyle.S(48) + pad;

            AcceptButton = save;
            CancelButton = cancel;
            ClientSize = new Size(pad * 2 + w, y);
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            var days = _days.Select(c => c.Checked).ToArray();
            if (!days.Any(d => d))
            {
                _error.Text = "Pick at least one working day.";
                return;
            }
            if (_until.Value <= _from.Value)
            {
                _error.Text = "The last session must end after the first one starts.";
                return;
            }
            TrainingData.SetHours(_trainer, days, (int)_from.Value, (int)_until.Value);
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>The trainer changes the fee for one session. Bookings already made keep the fee they were paid at.</summary>
    internal sealed class FeeDialog : Form
    {
        private readonly TrainerRecord _trainer;
        private readonly NumericUpDown _fee;
        private readonly Label _error;

        public FeeDialog(TrainerRecord trainer)
        {
            _trainer = trainer;
            DialogKit.Prepare(this, "Session fee");

            int pad = PageStyle.S(28), w = PageStyle.S(400), y = pad;
            DialogKit.Title(this, "MY SESSION FEE", pad, y, w);
            y += PageStyle.S(52);

            Controls.Add(DialogKit.Caption("Fee for one 1-hour session (pesos)", pad, y, w));
            y += PageStyle.S(24);
            _fee = new NumericUpDown { DecimalPlaces = 2, Minimum = 0m, Maximum = 100000m, Increment = 50m, ThousandsSeparator = true, Font = PageStyle.Body(15), Location = new Point(pad, y), Width = w, Value = trainer.Fee };
            Controls.Add(_fee);
            y += _fee.Height + PageStyle.S(8);

            Label note = PageStyle.MakeLabel("The new fee applies to sessions booked from now on. Sessions members already paid for keep their price.",
                PageStyle.Body(12), PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            note.SetBounds(pad, y, w, PageStyle.S(40));
            Controls.Add(note);
            y += PageStyle.S(44);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y += PageStyle.S(30);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton("Save fee", true);
            int bw = (w - PageStyle.S(12)) / 2;
            cancel.SetBounds(pad, y, bw, PageStyle.S(48));
            save.SetBounds(pad + bw + PageStyle.S(12), y, bw, PageStyle.S(48));
            save.Click += delegate
            {
                if (_fee.Value <= 0m)
                {
                    _error.Text = "Enter a fee greater than zero.";
                    return;
                }
                TrainingData.SetFee(_trainer, _fee.Value);
                DialogResult = DialogResult.OK;
            };
            Controls.Add(cancel);
            Controls.Add(save);
            y += PageStyle.S(48) + pad;

            AcceptButton = save;
            CancelButton = cancel;
            ClientSize = new Size(pad * 2 + w, y);
        }
    }

    // ================================================================== Schedule

    /// <summary>The trainer's week: open hours, blocked hours and booked sessions, updated as members book.</summary>
    internal sealed class TrainerSchedulePage : UserControl
    {
        private readonly TrainerRecord _t;
        private readonly CalendarHost _host;
        private readonly WeekBar _bar;
        private readonly Label _today, _week, _open, _awaiting;

        private readonly CardPanel _side;
        private readonly Label _when, _chip, _note, _empty;
        private readonly Label[] _caps = new Label[4];
        private readonly Label[] _vals = new Label[4];
        private readonly Button[] _buttons = new Button[3];
        private readonly Action[] _actions = new Action[3];
        private readonly System.Windows.Forms.Timer _tick;
        private DateTime? _selected;

        public TrainerSchedulePage(TrainerRecord trainer)
        {
            _t = trainer;
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            // ---- calendar card: week bar, legend, calendar
            var calCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _host = new CalendarHost { Dock = DockStyle.Fill };
            _host.Calendar.CellProvider = Provide;
            _host.Calendar.SlotClicked += delegate (object s, SlotEventArgs e) { _selected = e.Start; UpdateSide(); };
            _bar = new WeekBar { Dock = DockStyle.Top };
            _bar.WeekChanged += delegate
            {
                _host.Calendar.WeekStart = _bar.WeekStart;
                _selected = null;
                _host.Calendar.Selected = null;
                UpdateSide();
                UpdateStats();
            };
            var legend = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = PageStyle.S(44), BackColor = Color.White, Padding = new Padding(PageStyle.S(12), PageStyle.S(8), 0, 0) };
            AddLegend(legend, "Open", Color.White, PageStyle.Green, true);
            AddLegend(legend, "Booked", PageStyle.OrangeTint, PageStyle.OrangeDark, false);
            AddLegend(legend, "Mark now", PageStyle.AmberTint, PageStyle.Amber, false);
            AddLegend(legend, "Completed", PageStyle.GreenTint, PageStyle.Green, false);
            AddLegend(legend, "No-show", PageStyle.DangerTint, PageStyle.Danger, false);
            AddLegend(legend, "Blocked", PageStyle.Subtle, PageStyle.TextMuted, false);
            calCard.Controls.Add(_host);   // Fill first, then Bottom, then Top
            calCard.Controls.Add(legend);
            calCard.Controls.Add(_bar);

            // ---- side panel: details of the selected hour
            _side = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _side.Controls.Add(PageParts.CardTitle("SELECTED HOUR"));
            _when = PageStyle.MakeLabel("", PageStyle.Display(24), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _chip = PageStyle.MakeLabel("", PageStyle.BodyStrong(13), PageStyle.Green, PageStyle.GreenTint, ContentAlignment.MiddleCenter);
            _note = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            _note.AutoEllipsis = false;
            _empty = PageStyle.MakeLabel("Click an hour in the calendar to open or block it, or to manage a booked session.", PageStyle.Body(14),
                PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            _empty.AutoEllipsis = false;
            string[] captions = { "Client", "Member ID", "Fee paid", "Payment" };
            for (int i = 0; i < captions.Length; i++)
            {
                _caps[i] = PageStyle.MakeLabel(captions[i], PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                _vals[i] = PageStyle.MakeLabel("", PageStyle.BodyStrong(14), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleRight);
                _side.Controls.Add(_caps[i]);
                _side.Controls.Add(_vals[i]);
            }
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                _buttons[i] = PageStyle.MakeButton("", i == 0);
                _buttons[i].Click += delegate { if (_actions[index] != null) { _actions[index](); } };
                _side.Controls.Add(_buttons[i]);
            }
            _side.Controls.Add(_when);
            _side.Controls.Add(_chip);
            _side.Controls.Add(_note);
            _side.Controls.Add(_empty);
            _side.Resize += delegate { LayoutSide(); };

            var sideHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(320), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(24), 0, 0, 0) };
            sideHost.Controls.Add(_side);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(calCard);   // Fill first,
            content.Controls.Add(sideHost);  // then Right

            // ---- numbers
            var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = PageStyle.S(104), BackColor = PageStyle.Page, ColumnCount = 4, RowCount = 1 };
            for (int i = 0; i < 4; i++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            }
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _today = PageParts.AddStat(stats, 0, 4, "SESSIONS TODAY", PageStyle.TextPrimary, 32);
            _week = PageParts.AddStat(stats, 1, 4, "BOOKED THIS WEEK", PageStyle.Orange, 32);
            _open = PageParts.AddStat(stats, 2, 4, "OPEN HOURS THIS WEEK", PageStyle.Green, 32);
            _awaiting = PageParts.AddStat(stats, 3, 4, "WAITING TO BE MARKED", PageStyle.Amber, 32);

            // ---- header
            Button hours = PageStyle.MakeButton("Set my hours", true);
            hours.Click += delegate
            {
                using (var dialog = new HoursDialog(_t))
                {
                    dialog.ShowDialog(FindForm());
                }
            };
            Panel header = PageParts.MakeHeader("SCHEDULE", "Your week. Members book your open hours, and you see it here straight away.", hours, PageStyle.S(190));

            Controls.Add(content);
            Controls.Add(stats);
            Controls.Add(header);

            _host.Calendar.WeekStart = _bar.WeekStart;
            TrainingData.Changed += OnChanged;
            _tick = new System.Windows.Forms.Timer { Interval = 30000 };
            _tick.Tick += delegate { _host.Calendar.Invalidate(); UpdateStats(); UpdateSide(); };
            _tick.Start();
            Load += delegate { _host.ScrollToHour(Math.Max(_host.Calendar.FirstHour, _t.StartHour - 1)); };
            UpdateStats();
            UpdateSide();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                TrainingData.Changed -= OnChanged;
                _tick.Stop();
                _tick.Dispose();
            }
            base.Dispose(disposing);
        }

        private static void AddLegend(FlowLayoutPanel panel, string text, Color back, Color fore, bool border)
        {
            Label l = PageStyle.MakeLabel(text, PageStyle.BodyStrong(11), fore, back, ContentAlignment.MiddleCenter);
            l.Size = new Size(PageStyle.S(text.Length > 10 ? 124 : 82), PageStyle.S(26));
            l.Margin = new Padding(0, 0, PageStyle.S(8), 0);
            if (border) { l.BorderStyle = BorderStyle.FixedSingle; }
            panel.Controls.Add(l);
        }

        private void OnChanged(object sender, EventArgs e)
        {
            _host.Calendar.Invalidate();
            UpdateStats();
            UpdateSide();
        }

        // ---- what each hour looks like
        private CellInfo Provide(DateTime start)
        {
            DateTime now = TrainingData.Clock();
            BookingRecord b = TrainingData.ActiveBooking(_t.Id, start);
            if (b != null)
            {
                var ci = new CellInfo { Text = TrainingData.ShortName(b.MemberId), Clickable = true };
                switch (b.Status)
                {
                    case BookingStatus.Completed: ci.Back = PageStyle.GreenTint; ci.Sub = "Done"; ci.SubFore = PageStyle.Green; break;
                    case BookingStatus.NoShow: ci.Back = PageStyle.DangerTint; ci.Sub = "No-show"; ci.SubFore = PageStyle.Danger; break;
                    default:
                        if (b.Start <= now) { ci.Back = PageStyle.AmberTint; ci.Sub = "Mark now"; ci.SubFore = PageStyle.Amber; }
                        else { ci.Back = PageStyle.OrangeTint; ci.Sub = "Booked"; ci.SubFore = PageStyle.OrangeDark; }
                        break;
                }
                return ci;
            }
            if (start <= now)
            {
                return new CellInfo { Back = PageStyle.Page };
            }
            if (TrainingData.IsOpen(_t, start))
            {
                return new CellInfo { Text = "Open", Fore = PageStyle.Green, Clickable = true };
            }
            if (TrainingData.TemplateOpen(_t, start))
            {
                return new CellInfo { Text = "Blocked", Fore = PageStyle.TextMuted, Back = PageStyle.Subtle, Clickable = true };
            }
            return new CellInfo { Back = PageStyle.Page, Clickable = true }; // outside the weekly hours: click to open it once
        }

        private void UpdateStats()
        {
            DateTime now = TrainingData.Clock();
            DateTime weekStart = _host.Calendar.WeekStart;
            Func<BookingRecord, bool> mine = b => b.TrainerId == _t.Id && b.Status != BookingStatus.Cancelled;
            _today.Text = TrainingData.Bookings.Count(b => mine(b) && b.Start.Date == now.Date).ToString(CultureInfo.InvariantCulture);
            _week.Text = TrainingData.Bookings.Count(b => mine(b) && b.Start >= weekStart && b.Start < weekStart.AddDays(7)).ToString(CultureInfo.InvariantCulture);
            _open.Text = TrainingData.OpenSlotsInWeek(_t, weekStart).ToString(CultureInfo.InvariantCulture);
            _awaiting.Text = TrainingData.AwaitingAttendance(_t.Id).ToString(CultureInfo.InvariantCulture);
        }

        // ---- the side panel
        private void LayoutSide()
        {
            int pad = PageStyle.S(24);
            int w = _side.ClientSize.Width - pad * 2;
            if (w <= 0) { return; }
            _empty.SetBounds(pad, PageStyle.S(76), w, PageStyle.S(80));
            _when.SetBounds(pad, PageStyle.S(70), w, PageStyle.S(40));
            _chip.SetBounds(pad, PageStyle.S(114), PageStyle.S(190), PageStyle.S(28));
            int y = PageStyle.S(160);
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].SetBounds(pad, y, PageStyle.S(110), PageStyle.S(28));
                _vals[i].SetBounds(pad + PageStyle.S(110), y, w - PageStyle.S(110), PageStyle.S(28));
                y += PageStyle.S(34);
            }
            _note.SetBounds(pad, PageStyle.S(160), w, PageStyle.S(120));

            int bottom = _side.ClientSize.Height - pad;
            for (int i = 0; i < 3; i++)
            {
                _buttons[i].SetBounds(pad, bottom - PageStyle.S(46) * (i + 1) - PageStyle.S(10) * i, w, PageStyle.S(46));
            }
        }

        private void SetButton(int i, string text, Action action)
        {
            _buttons[i].Text = text;
            _buttons[i].Visible = text != null;
            _buttons[i].Enabled = action != null;
            _actions[i] = action;
        }

        private void Warn(string message)
        {
            MessageBox.Show(FindForm(), message, "Schedule", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void UpdateSide()
        {
            bool has = _selected.HasValue;
            _empty.Visible = !has;
            _when.Visible = has;
            _chip.Visible = has;
            for (int i = 0; i < 4; i++) { _caps[i].Visible = false; _vals[i].Visible = false; }
            _note.Visible = false;
            for (int i = 0; i < 3; i++) { SetButton(i, null, null); }
            if (!has)
            {
                LayoutSide();
                return;
            }

            DateTime s = _selected.Value;
            DateTime now = TrainingData.Clock();
            CultureInfo inv = CultureInfo.InvariantCulture;
            _when.Text = s.ToString("ddd, MMM d", inv) + "  " + s.ToString("h tt", inv);
            BookingRecord b = TrainingData.ActiveBooking(_t.Id, s);

            if (b != null)
            {
                SessionPayment pay = TrainingData.PaymentOf(b);
                string status = TrainingData.SessionStatus(b);
                _chip.Text = status;
                _chip.ForeColor = PageStyle.StatusColor(status);
                _chip.BackColor = PageStyle.StatusTint(status);
                for (int i = 0; i < 4; i++) { _caps[i].Visible = true; _vals[i].Visible = true; }
                _vals[0].Text = TrainingData.MemberName(b.MemberId);
                _vals[1].Text = b.MemberId;
                _vals[2].Text = TrainingData.Money(b.Fee);
                _vals[3].Text = pay != null ? pay.Method + " (" + pay.Status + ")" : "-";

                if (b.Status == BookingStatus.Booked && b.Start <= now)
                {
                    SetButton(0, "Mark attended", delegate { MarkAttended(b); });
                    SetButton(1, "Mark no-show", delegate { MarkNoShow(b); });
                    SetButton(2, "Cancel and refund", delegate { CancelAndRefund(b); });
                }
                else if (b.Status == BookingStatus.Booked)
                {
                    SetButton(0, "Cancel and refund", delegate { CancelAndRefund(b); });
                }
                else if (b.Status == BookingStatus.Completed)
                {
                    if (TrainingData.HasWorkout(b))
                    {
                        SetButton(0, "View workout", delegate { ViewWorkout(b); });
                    }
                    else
                    {
                        SetButton(0, "Log workout", delegate { LogWorkout(b); });
                    }
                }
            }
            else if (s <= now)
            {
                _chip.Text = "Past";
                _chip.ForeColor = PageStyle.TextMuted;
                _chip.BackColor = PageStyle.Subtle;
                _note.Visible = true;
                _note.Text = "This hour has passed and nothing was booked.";
            }
            else if (TrainingData.IsOpen(_t, s))
            {
                _chip.Text = "Open";
                _chip.ForeColor = PageStyle.Green;
                _chip.BackColor = PageStyle.GreenTint;
                _note.Visible = true;
                _note.Text = "Members can book this hour for " + TrainingData.Money(_t.Fee) + ".";
                SetButton(0, "Block this hour", delegate { Toggle(s, false); });
            }
            else
            {
                bool inHours = TrainingData.TemplateOpen(_t, s);
                _chip.Text = inHours ? "Blocked" : "Closed";
                _chip.ForeColor = PageStyle.TextMuted;
                _chip.BackColor = PageStyle.Subtle;
                _note.Visible = true;
                _note.Text = inHours ? "You blocked this hour, so members cannot book it." : "This hour is outside your weekly hours.";
                SetButton(0, "Open this hour", delegate { Toggle(s, true); });
            }
            LayoutSide();
        }

        // ---- actions
        private void Toggle(DateTime s, bool open)
        {
            string error;
            if (!TrainingData.SetOpen(_t, s, open, out error))
            {
                Warn(error);
            }
        }

        private void MarkAttended(BookingRecord b)
        {
            if (!TrainingData.MarkAttended(b))
            {
                Warn("This session cannot be marked yet.");
                return;
            }
            DialogResult answer = MessageBox.Show(FindForm(), "Marked as attended. You earned " + TrainingData.Money(b.Fee) + ".\n\nLog this client's workout now?",
                "Session completed", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer == DialogResult.Yes)
            {
                LogWorkout(b);
            }
        }

        private void MarkNoShow(BookingRecord b)
        {
            if (MessageBox.Show(FindForm(), TrainingData.MemberName(b.MemberId) + " did not show up?\nYou keep the session fee, and the client is not refunded.",
                    "Mark no-show", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            TrainingData.MarkNoShow(b);
        }

        private void CancelAndRefund(BookingRecord b)
        {
            if (MessageBox.Show(FindForm(), "Cancel this session and refund " + TrainingData.Money(b.Fee) + " to " + TrainingData.MemberName(b.MemberId) + "?",
                    "Cancel session", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            bool refunded;
            TrainingData.Cancel(b, "Trainer", out refunded);
        }

        private void LogWorkout(BookingRecord b)
        {
            using (var dialog = new WorkoutDialog(b.MemberId, _t, b))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        private void ViewWorkout(BookingRecord b)
        {
            WorkoutLog log = TrainingData.Workouts.FirstOrDefault(w => w.BookingId == b.Id);
            if (log == null) { return; }
            using (var dialog = new WorkoutViewDialog(log))
            {
                dialog.ShowDialog(FindForm());
            }
        }
    }

    // ================================================================== Clients

    /// <summary>The trainer's clients, and each client's workouts, attendance, personal bests and milestones.</summary>
    internal sealed class TrainerClientsPage : UserControl
    {
        private readonly TrainerRecord _t;
        private readonly ListView _list;
        private readonly ProgressView _progress;
        private readonly Label _name, _sub, _empty;
        private readonly Button _log, _milestone;
        private readonly Panel _detail;
        private string _memberId;

        public TrainerClientsPage(TrainerRecord trainer)
        {
            _t = trainer;
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            // ---- client list
            var listCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _list = new ListView { Dock = DockStyle.Fill };
            _list.Columns.Add("Client", PageStyle.S(170));
            _list.Columns.Add("Attended", PageStyle.S(90), HorizontalAlignment.Right);
            _list.Columns.Add("Next session", PageStyle.S(130));
            ListStyler.Apply(_list, -1);
            ListStyler.Stretch(_list, 0);
            _list.SelectedIndexChanged += delegate
            {
                ShowClient(_list.SelectedItems.Count > 0 ? (string)_list.SelectedItems[0].Tag : null);
            };
            listCard.Controls.Add(_list);
            listCard.Controls.Add(PageParts.CardTitle("MY CLIENTS"));
            var listHost = new Panel { Dock = DockStyle.Left, Width = PageStyle.S(390), BackColor = PageStyle.Page, Padding = new Padding(0, 0, PageStyle.S(24), 0) };
            listHost.Controls.Add(listCard);

            // ---- client detail: name, buttons, progress
            _progress = new ProgressView();
            _detail = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page };
            var top = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(76), BackColor = PageStyle.Page };
            _name = PageStyle.MakeLabel("", PageStyle.Display(28), PageStyle.TextPrimary, PageStyle.Page, ContentAlignment.MiddleLeft);
            _sub = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.MiddleLeft);
            _log = PageStyle.MakeButton("Log workout", true);
            _milestone = PageStyle.MakeButton("Add milestone", false);
            _log.Click += delegate { LogWorkout(); };
            _milestone.Click += delegate { AddMilestone(); };
            top.Controls.Add(_name);
            top.Controls.Add(_sub);
            top.Controls.Add(_log);
            top.Controls.Add(_milestone);
            top.Resize += delegate
            {
                int bw = PageStyle.S(150), gap = PageStyle.S(10);
                _log.SetBounds(top.ClientSize.Width - bw, PageStyle.S(16), bw, PageStyle.S(44));
                _milestone.SetBounds(top.ClientSize.Width - bw * 2 - gap, PageStyle.S(16), bw, PageStyle.S(44));
                _name.SetBounds(0, 0, Math.Max(PageStyle.S(100), top.ClientSize.Width - bw * 2 - gap * 2), PageStyle.S(44));
                _sub.SetBounds(0, PageStyle.S(44), Math.Max(PageStyle.S(100), top.ClientSize.Width - bw * 2 - gap * 2), PageStyle.S(26));
            };
            _detail.Controls.Add(_progress); // Fill first, then Top
            _detail.Controls.Add(top);
            _empty = PageStyle.MakeLabel("Clients appear here once they book a session with you.", PageStyle.Body(15), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.TopLeft);
            _empty.Dock = DockStyle.Fill;

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(_detail);  // Fill first,
            content.Controls.Add(_empty);
            content.Controls.Add(listHost); // then Left
            _empty.BringToFront();

            Controls.Add(content);
            Controls.Add(PageParts.MakeHeader("CLIENTS", "Workouts, attendance and progress for the people you train", null, 0));

            TrainingData.Changed += OnChanged;
            Refill();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                TrainingData.Changed -= OnChanged;
            }
            base.Dispose(disposing);
        }

        private void OnChanged(object sender, EventArgs e)
        {
            Refill();
        }

        private void Refill()
        {
            string keep = _memberId;
            DateTime now = TrainingData.Clock();
            var ids = TrainingData.Bookings.Where(b => b.TrainerId == _t.Id).Select(b => b.MemberId).Distinct()
                .OrderBy(id => TrainingData.MemberName(id)).ToList();

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (string id in ids)
            {
                var item = new ListViewItem(TrainingData.MemberName(id)) { Tag = id };
                item.SubItems.Add(TrainingData.Bookings.Count(b => b.TrainerId == _t.Id && b.MemberId == id && b.Status == BookingStatus.Completed).ToString(CultureInfo.InvariantCulture));
                BookingRecord next = TrainingData.Bookings.Where(b => b.TrainerId == _t.Id && b.MemberId == id && b.Status == BookingStatus.Booked && b.Start > now)
                    .OrderBy(b => b.Start).FirstOrDefault();
                item.SubItems.Add(next != null ? next.Start.ToString("MMM d, h tt", CultureInfo.InvariantCulture) : "-");
                _list.Items.Add(item);
                if (id == keep) { item.Selected = true; }
            }
            _list.EndUpdate();

            bool any = ids.Count > 0;
            _empty.Visible = !any;
            _detail.Visible = any;
            if (any && _list.SelectedItems.Count == 0)
            {
                _list.Items[0].Selected = true;
            }
        }

        private void ShowClient(string memberId)
        {
            _memberId = memberId;
            bool has = memberId != null;
            _detail.Visible = has;
            if (!has) { return; }
            Member m = MockData.Members.FirstOrDefault(x => x.Id == memberId);
            _name.Text = TrainingData.MemberName(memberId);
            _sub.Text = memberId + (m != null ? "  -  " + m.Plan + (m.IsActive ? "" : "  (membership expired)") : "");
            _progress.SetMember(memberId);
        }

        private void LogWorkout()
        {
            if (_memberId == null) { return; }
            BookingRecord suggested = TrainingData.UnloggedSessions(_memberId, _t.Id).FirstOrDefault();
            using (var dialog = new WorkoutDialog(_memberId, _t, suggested))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        private void AddMilestone()
        {
            if (_memberId == null) { return; }
            using (var dialog = new MilestoneDialog(_memberId, _t.Name))
            {
                dialog.ShowDialog(FindForm());
            }
        }
    }

    // ================================================================== Earnings

    /// <summary>What members paid for each session, and what the trainer has earned.</summary>
    internal sealed class TrainerEarningsPage : UserControl
    {
        private readonly TrainerRecord _t;
        private readonly ListView _list;
        private readonly Label _earned, _held, _done, _refunded;

        public TrainerEarningsPage(TrainerRecord trainer)
        {
            _t = trainer;
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _list = new ListView { Dock = DockStyle.Fill };
            _list.Columns.Add("Session", PageStyle.S(150));
            _list.Columns.Add("Client", PageStyle.S(160));
            _list.Columns.Add("Receipt", PageStyle.S(90));
            _list.Columns.Add("Fee", PageStyle.S(100), HorizontalAlignment.Right);
            _list.Columns.Add("Method", PageStyle.S(150));
            _list.Columns.Add("Payment", PageStyle.S(100));
            _list.Columns.Add("Session status", PageStyle.S(190));
            ListStyler.Apply(_list, 6);
            ListStyler.Stretch(_list, 1);
            card.Controls.Add(_list);
            card.Controls.Add(PageParts.CardTitle("SESSION PAYMENTS FROM MEMBERS"));

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(card);

            var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = PageStyle.S(104), BackColor = PageStyle.Page, ColumnCount = 4, RowCount = 1 };
            for (int i = 0; i < 4; i++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            }
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _earned = PageParts.AddStat(stats, 0, 4, "EARNED, LAST 30 DAYS", PageStyle.Green, 30);
            _held = PageParts.AddStat(stats, 1, 4, "PAID, SESSION STILL TO COME", PageStyle.Amber, 30);
            _done = PageParts.AddStat(stats, 2, 4, "SESSIONS DONE, LAST 30 DAYS", PageStyle.TextPrimary, 30);
            _refunded = PageParts.AddStat(stats, 3, 4, "REFUNDED TO MEMBERS", PageStyle.TextMuted, 30);

            Button fee = PageStyle.MakeButton("Change my fee", true);
            fee.Click += delegate
            {
                using (var dialog = new FeeDialog(_t))
                {
                    dialog.ShowDialog(FindForm());
                }
            };

            Controls.Add(content);
            Controls.Add(stats);
            Controls.Add(PageParts.MakeHeader("EARNINGS", "Members pay when they book. You earn the fee once the session is marked attended.", fee, PageStyle.S(190)));

            TrainingData.Changed += OnChanged;
            Refill();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                TrainingData.Changed -= OnChanged;
            }
            base.Dispose(disposing);
        }

        private void OnChanged(object sender, EventArgs e)
        {
            Refill();
        }

        private void Refill()
        {
            DateTime from = TrainingData.Clock().Date.AddDays(-30);
            _earned.Text = TrainingData.Money(TrainingData.EarnedSince(_t.Id, from));
            _held.Text = TrainingData.Money(TrainingData.Held(_t.Id));
            _done.Text = TrainingData.CompletedSince(_t.Id, from).ToString(CultureInfo.InvariantCulture);
            _refunded.Text = TrainingData.Money(TrainingData.RefundedTotal(_t.Id));

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (BookingRecord b in TrainingData.Bookings.Where(x => x.TrainerId == _t.Id).OrderByDescending(x => x.Start))
            {
                SessionPayment p = TrainingData.PaymentOf(b);
                var item = new ListViewItem(PageStyle.DateTimeText(b.Start)) { Tag = b };
                item.SubItems.Add(TrainingData.MemberName(b.MemberId));
                item.SubItems.Add(b.PaymentReceipt);
                item.SubItems.Add(TrainingData.Money(b.Fee));
                item.SubItems.Add(p != null ? p.Method : "-");
                item.SubItems.Add(p != null ? p.Status : "-");
                item.SubItems.Add(TrainingData.SessionStatus(b));
                _list.Items.Add(item);
            }
            _list.EndUpdate();
        }
    }

    // ================================================================== the trainer's window

    internal sealed class TrainerPortalForm : PortalShell
    {
        private readonly TrainerRecord _trainer;

        public TrainerPortalForm(TrainerRecord trainer)
        {
            if (trainer == null)
            {
                throw new ArgumentNullException("trainer");
            }
            _trainer = trainer;
            Build("FitDesk Central - Trainer", trainer.Name, "Trainer  \u00B7  " + trainer.Id, new List<NavEntry>
            {
                NavEntry.Page("Schedule", delegate { return new TrainerSchedulePage(_trainer); }),
                NavEntry.Page("Clients", delegate { return new TrainerClientsPage(_trainer); }),
                NavEntry.Page("Earnings", delegate { return new TrainerEarningsPage(_trainer); }),
                NavEntry.Page("My ID", delegate { return new FitDeskCentral.Portal.TrainerIdPage(_trainer); })
            });
        }
    }
}