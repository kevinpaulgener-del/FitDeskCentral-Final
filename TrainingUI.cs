// FitDesk Central - shared training screens: week calendar, progress view, workout dialogs, portal window frame.
// Needs TrainingData.cs and MembersBillingPages.cs. Everything is built in code (no designer, no .resx).

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using FitDeskCentral.Pages;

namespace FitDeskCentral.Training
{
    // ================================================================== week calendar

    /// <summary>What one hour of the calendar looks like. The screen that uses the calendar decides this.</summary>
    internal sealed class CellInfo
    {
        public string Text = "";
        public string Sub = "";
        public Color Back = Color.White;
        public Color Fore = PageStyle.TextPrimary;
        public Color SubFore = PageStyle.TextMuted;
        public bool Clickable;
    }

    internal sealed class SlotEventArgs : EventArgs
    {
        public DateTime Start;
    }

    /// <summary>A week (Monday to Sunday) by hour. The cell contents come from <see cref="CellProvider"/>.</summary>
    internal sealed class WeekCalendar : Control
    {
        internal int FirstHour = 6;
        internal int EndHour = 21;                         // the last row is the hour before this
        internal Func<DateTime, CellInfo> CellProvider;
        internal event EventHandler<SlotEventArgs> SlotClicked;

        private DateTime _week = TrainingData.MondayOf(DateTime.Today);
        private DateTime? _selected;
        private DateTime? _hover;
        private readonly Font _fHead = PageStyle.BodyStrong(11);
        private readonly Font _fDate = PageStyle.BodyStrong(13);
        private readonly Font _fHour = PageStyle.Body(11);
        private readonly Font _fText = PageStyle.BodyStrong(12);
        private readonly Font _fSub = PageStyle.Body(11);

        public WeekCalendar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal DateTime WeekStart
        {
            get { return _week; }
            set { _week = TrainingData.MondayOf(value); Invalidate(); }
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal DateTime? Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        internal int TimeWidth { get { return PageStyle.S(64); } }
        internal int HeaderHeight { get { return PageStyle.S(54); } }
        internal int RowHeight { get { return PageStyle.S(46); } }
        internal int MinWidth { get { return TimeWidth + 7 * PageStyle.S(72); } }
        internal int PreferredHeight { get { return HeaderHeight + (EndHour - FirstHour) * RowHeight + 1; } }
        internal int HourOffset(int hour) { return Math.Max(0, (hour - FirstHour) * RowHeight); }

        private float ColumnWidth { get { return (Width - TimeWidth) / 7f; } }

        private DateTime? HitTest(Point p)
        {
            if (p.X < TimeWidth || p.Y < HeaderHeight)
            {
                return null;
            }
            int day = Math.Min(6, (int)((p.X - TimeWidth) / ColumnWidth));
            int hour = FirstHour + (p.Y - HeaderHeight) / RowHeight;
            if (hour >= EndHour)
            {
                return null;
            }
            return _week.AddDays(day).AddHours(hour);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            DateTime? hit = HitTest(e.Location);
            if (hit != _hover)
            {
                _hover = hit;
                Invalidate();
            }
            bool clickable = hit.HasValue && CellProvider != null && CellProvider(hit.Value).Clickable;
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = null;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            DateTime? hit = HitTest(e.Location);
            if (!hit.HasValue || CellProvider == null || !CellProvider(hit.Value).Clickable)
            {
                return;
            }
            _selected = hit;
            Invalidate();
            EventHandler<SlotEventArgs> handler = SlotClicked;
            if (handler != null)
            {
                handler(this, new SlotEventArgs { Start = hit.Value });
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fHead.Dispose(); _fDate.Dispose(); _fHour.Dispose(); _fText.Dispose(); _fSub.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            int tw = TimeWidth, hh = HeaderHeight, rh = RowHeight;
            float colW = ColumnWidth;
            DateTime now = TrainingData.Clock();
            CultureInfo inv = CultureInfo.InvariantCulture;
            TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            TextFormatFlags center = tf | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;

            using (var headerBack = new SolidBrush(PageStyle.Subtle))
            {
                g.FillRectangle(headerBack, 0, 0, Width, hh);
            }

            using (var line = new Pen(PageStyle.Border))
            {
                // day headers
                for (int d = 0; d < 7; d++)
                {
                    DateTime day = _week.AddDays(d);
                    int x0 = tw + (int)Math.Round(d * colW), x1 = tw + (int)Math.Round((d + 1) * colW);
                    bool isToday = day.Date == now.Date;
                    TextRenderer.DrawText(g, day.ToString("ddd", inv).ToUpperInvariant(), _fHead,
                        new Rectangle(x0, PageStyle.S(8), x1 - x0, PageStyle.S(18)), isToday ? PageStyle.OrangeDark : PageStyle.TextMuted, center);
                    TextRenderer.DrawText(g, day.ToString("MMM d", inv), _fDate,
                        new Rectangle(x0, PageStyle.S(26), x1 - x0, PageStyle.S(22)), isToday ? PageStyle.OrangeDark : PageStyle.TextPrimary, center);
                }
                g.DrawLine(line, 0, hh - 1, Width, hh - 1);

                // hours and cells
                for (int h = FirstHour; h < EndHour; h++)
                {
                    int y = hh + (h - FirstHour) * rh;
                    TextRenderer.DrawText(g, DateTime.Today.AddHours(h).ToString("h tt", inv), _fHour,
                        new Rectangle(0, y + PageStyle.S(4), tw - PageStyle.S(8), PageStyle.S(18)), PageStyle.TextMuted, tf | TextFormatFlags.Right);

                    for (int d = 0; d < 7; d++)
                    {
                        int x0 = tw + (int)Math.Round(d * colW), x1 = tw + (int)Math.Round((d + 1) * colW);
                        var cell = new Rectangle(x0, y, x1 - x0, rh);
                        DateTime start = _week.AddDays(d).AddHours(h);
                        CellInfo ci = CellProvider != null ? CellProvider(start) : null;
                        if (ci == null)
                        {
                            ci = new CellInfo { Back = PageStyle.Page };
                        }

                        using (var back = new SolidBrush(ci.Back))
                        {
                            g.FillRectangle(back, cell);
                        }
                        if (_hover.HasValue && _hover.Value == start && ci.Clickable)
                        {
                            using (var over = new SolidBrush(Color.FromArgb(40, PageStyle.OrangeBright)))
                            {
                                g.FillRectangle(over, cell);
                            }
                        }
                        g.DrawLine(line, cell.Right - 1, cell.Y, cell.Right - 1, cell.Bottom - 1);
                        g.DrawLine(line, cell.X, cell.Bottom - 1, cell.Right - 1, cell.Bottom - 1);

                        var inner = new Rectangle(cell.X + PageStyle.S(3), cell.Y, cell.Width - PageStyle.S(6), cell.Height);
                        if (!string.IsNullOrEmpty(ci.Text) && string.IsNullOrEmpty(ci.Sub))
                        {
                            TextRenderer.DrawText(g, ci.Text, _fText, inner, ci.Fore, center);
                        }
                        else if (!string.IsNullOrEmpty(ci.Text))
                        {
                            TextRenderer.DrawText(g, ci.Text, _fText, new Rectangle(inner.X, cell.Y + PageStyle.S(5), inner.Width, rh / 2 - PageStyle.S(4)), ci.Fore, center);
                            TextRenderer.DrawText(g, ci.Sub, _fSub, new Rectangle(inner.X, cell.Y + rh / 2, inner.Width, rh / 2 - PageStyle.S(5)), ci.SubFore, center);
                        }

                        if (_selected.HasValue && _selected.Value == start)
                        {
                            using (var pen = new Pen(PageStyle.OrangeBright, 2))
                            {
                                g.DrawRectangle(pen, cell.X + 1, cell.Y + 1, cell.Width - 3, cell.Height - 3);
                            }
                        }
                    }
                }
                g.DrawLine(line, tw - 1, hh, tw - 1, Height);
            }

            // the "now" line, in today's column
            int todayIndex = (int)(now.Date - _week).TotalDays;
            double hoursIntoDay = now.TimeOfDay.TotalHours;
            if (todayIndex >= 0 && todayIndex < 7 && hoursIntoDay >= FirstHour && hoursIntoDay < EndHour)
            {
                int y = hh + (int)((hoursIntoDay - FirstHour) * rh);
                int x0 = tw + (int)Math.Round(todayIndex * colW), x1 = tw + (int)Math.Round((todayIndex + 1) * colW);
                using (var red = new Pen(PageStyle.Danger, 2))
                using (var dot = new SolidBrush(PageStyle.Danger))
                {
                    g.DrawLine(red, x0, y, x1, y);
                    g.FillEllipse(dot, x0 - 4, y - 4, 8, 8);
                }
            }
        }
    }

    /// <summary>Scrolls the calendar when the window is small and keeps it as wide as the window.</summary>
    internal sealed class CalendarHost : Panel
    {
        internal readonly WeekCalendar Calendar = new WeekCalendar();

        public CalendarHost()
        {
            AutoScroll = true;
            BackColor = Color.White;
            Controls.Add(Calendar);
            Resize += delegate { Fit(); };
            Fit();
        }

        internal void Fit()
        {
            int w = ClientSize.Width;
            if (Calendar.PreferredHeight > ClientSize.Height)
            {
                w -= SystemInformation.VerticalScrollBarWidth;
            }
            Calendar.Width = Math.Max(Calendar.MinWidth, w);
            Calendar.Height = Calendar.PreferredHeight;
        }

        internal void ScrollToHour(int hour)
        {
            AutoScrollPosition = new Point(0, Calendar.HourOffset(hour));
        }
    }

    /// <summary>Previous / Today / Next buttons and the date range of the week on show.</summary>
    internal sealed class WeekBar : Panel
    {
        private DateTime _week = TrainingData.MondayOf(TrainingData.Clock());
        private readonly Button _prev, _today, _next;
        private readonly Label _label;

        internal event EventHandler WeekChanged;

        public WeekBar()
        {
            Height = PageStyle.S(56);
            BackColor = Color.White;
            _prev = PageStyle.MakeButton("<", false);
            _today = PageStyle.MakeButton("Today", false);
            _next = PageStyle.MakeButton(">", false);
            _label = PageStyle.MakeLabel("", PageStyle.BodyStrong(15), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _prev.Click += delegate { Step(-7); };
            _next.Click += delegate { Step(7); };
            _today.Click += delegate { _week = TrainingData.MondayOf(TrainingData.Clock()); Changed(); };
            Controls.Add(_prev);
            Controls.Add(_today);
            Controls.Add(_next);
            Controls.Add(_label);
            Resize += delegate { LayoutBar(); };
            LayoutBar();
            UpdateLabel();
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal DateTime WeekStart
        {
            get { return _week; }
            set { _week = TrainingData.MondayOf(value); UpdateLabel(); }
        }

        private void LayoutBar()
        {
            int y = PageStyle.S(10), h = PageStyle.S(36);
            _prev.SetBounds(PageStyle.S(16), y, PageStyle.S(44), h);
            _today.SetBounds(PageStyle.S(66), y, PageStyle.S(84), h);
            _next.SetBounds(PageStyle.S(156), y, PageStyle.S(44), h);
            _label.SetBounds(PageStyle.S(216), y, Math.Max(PageStyle.S(100), ClientSize.Width - PageStyle.S(232)), h);
        }

        private void Step(int days)
        {
            _week = _week.AddDays(days);
            Changed();
        }

        private void Changed()
        {
            UpdateLabel();
            EventHandler h = WeekChanged;
            if (h != null)
            {
                h(this, EventArgs.Empty);
            }
        }

        private void UpdateLabel()
        {
            DateTime end = _week.AddDays(6);
            _label.Text = _week.ToString("MMM d", CultureInfo.InvariantCulture) + "  -  " + end.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        }
    }

    // ================================================================== volume chart

    internal sealed class BarPoint
    {
        public string Label;
        public decimal Value;
    }

    /// <summary>Simple bar chart: training volume (sets x reps x kg) of the latest workouts.</summary>
    internal sealed class VolumeChart : Control
    {
        private List<BarPoint> _points = new List<BarPoint>();
        private readonly Font _small = PageStyle.Body(11);
        private readonly Font _value = PageStyle.BodyStrong(11);

        public VolumeChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal List<BarPoint> Points
        {
            get { return _points; }
            set { _points = value ?? new List<BarPoint>(); Invalidate(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _small.Dispose();
                _value.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            if (_points.Count == 0)
            {
                TextRenderer.DrawText(g, "No workouts with weights logged yet.", _small, ClientRectangle, PageStyle.TextMuted, flags);
                return;
            }

            int left = PageStyle.S(16), right = PageStyle.S(16), top = PageStyle.S(24), bottom = PageStyle.S(26);
            int plotW = Width - left - right, plotH = Height - top - bottom;
            if (plotW <= 0 || plotH <= 0)
            {
                return;
            }
            decimal max = Math.Max(1m, _points.Max(p => p.Value));
            int slot = plotW / _points.Count;
            int barW = Math.Min(PageStyle.S(56), (int)(slot * 0.62));

            using (var axis = new Pen(PageStyle.Border))
            using (var bar = new SolidBrush(PageStyle.OrangeBright))
            {
                g.DrawLine(axis, left, top + plotH, left + plotW, top + plotH);
                for (int i = 0; i < _points.Count; i++)
                {
                    int bh = (int)(plotH * (double)(_points[i].Value / max));
                    int x = left + i * slot + (slot - barW) / 2;
                    int y = top + plotH - bh;
                    if (bh > 0)
                    {
                        g.FillRectangle(bar, x, y, barW, bh);
                    }
                    TextRenderer.DrawText(g, _points[i].Value.ToString("#,##0", CultureInfo.InvariantCulture), _value,
                        new Rectangle(x - slot / 4, y - PageStyle.S(20), barW + slot / 2, PageStyle.S(18)), PageStyle.TextPrimary, flags);
                    TextRenderer.DrawText(g, _points[i].Label, _small,
                        new Rectangle(left + i * slot, top + plotH + PageStyle.S(4), slot, PageStyle.S(18)), PageStyle.TextMuted, flags);
                }
            }
        }
    }

    // ================================================================== progress view (used by member and trainer)

    /// <summary>Everything about one member's training progress: numbers, chart, and four lists.</summary>
    internal sealed class ProgressView : Panel
    {
        private string _memberId;
        private readonly Label[] _stat = new Label[4];
        private readonly VolumeChart _chart = new VolumeChart();
        private readonly Button[] _tabs = new Button[4];
        private readonly ListView[] _lists = new ListView[4];

        public ProgressView()
        {
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;

            // ---- the four lists
            var listCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            string[][] columns =
            {
                new[] { "Date", "Workout", "With", "Volume" },
                new[] { "When", "Trainer", "Status" },
                new[] { "Exercise", "Best lift", "Date" },
                new[] { "Date", "Milestone", "Added by" }
            };
            int[][] widths =
            {
                new[] { 120, 200, 150, 110 },
                new[] { 190, 200, 190 },
                new[] { 200, 170, 130 },
                new[] { 120, 260, 170 }
            };
            int[] stretch = { 1, 1, 0, 1 };
            int[] statusCol = { -1, 2, -1, -1 };
            for (int i = 0; i < 4; i++)
            {
                var lv = new ListView { Dock = DockStyle.Fill, Visible = i == 0 };
                for (int c = 0; c < columns[i].Length; c++)
                {
                    lv.Columns.Add(columns[i][c], PageStyle.S(widths[i][c]), i == 0 && c == 3 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
                }
                ListStyler.Apply(lv, statusCol[i]);
                ListStyler.Stretch(lv, stretch[i]);
                _lists[i] = lv;
                listCard.Controls.Add(lv);
            }
            _lists[0].DoubleClick += delegate { OpenSelectedWorkout(); };

            // ---- tab buttons
            var tabBar = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(48), BackColor = PageStyle.Page };
            string[] tabNames = { "Workouts", "Attendance", "Personal bests", "Milestones" };
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                var b = PageStyle.MakeButton(tabNames[i], false);
                b.Font = PageStyle.BodyStrong(13);
                b.Click += delegate { SelectTab(index); };
                _tabs[i] = b;
                tabBar.Controls.Add(b);
            }
            tabBar.Resize += delegate
            {
                int w = Math.Min(PageStyle.S(150), (tabBar.ClientSize.Width - PageStyle.S(18)) / 4);
                for (int i = 0; i < 4; i++)
                {
                    _tabs[i].SetBounds(i * (w + PageStyle.S(6)), PageStyle.S(6), w, PageStyle.S(38));
                }
            };

            // ---- chart card
            var chartCard = new CardPanel { Dock = DockStyle.Top, Height = PageStyle.S(190), Padding = new Padding(1) };
            _chart.Dock = DockStyle.Fill;
            chartCard.Controls.Add(_chart);
            chartCard.Controls.Add(PageParts.CardTitle("VOLUME PER WORKOUT (KG LIFTED)"));

            // ---- numbers
            var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = PageStyle.S(96), BackColor = PageStyle.Page, ColumnCount = 4, RowCount = 1 };
            for (int i = 0; i < 4; i++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            }
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            string[] captions = { "SESSIONS ATTENDED", "ATTENDANCE RATE", "WORKOUTS LOGGED", "TOTAL VOLUME" };
            Color[] colors = { PageStyle.Green, PageStyle.TextPrimary, PageStyle.TextPrimary, PageStyle.Orange };
            for (int i = 0; i < 4; i++)
            {
                _stat[i] = PageParts.AddStat(stats, i, 4, captions[i], colors[i], 24);
            }

            Controls.Add(listCard);                                                                   // Fill first,
            Controls.Add(tabBar);                                                                     // then the Top panels:
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = PageStyle.S(12), BackColor = PageStyle.Page });
            Controls.Add(chartCard);
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = PageStyle.S(12), BackColor = PageStyle.Page });
            Controls.Add(stats);                                                                      // the last added sits highest

            SelectTab(0);
            TrainingData.Changed += OnChanged;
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

        internal void SetMember(string memberId)
        {
            _memberId = memberId;
            Refill();
        }

        private void SelectTab(int index)
        {
            for (int i = 0; i < 4; i++)
            {
                bool on = i == index;
                _lists[i].Visible = on;
                _tabs[i].BackColor = on ? PageStyle.Ink900 : Color.White;
                _tabs[i].ForeColor = on ? Color.White : PageStyle.Ink900;
                _tabs[i].FlatAppearance.MouseOverBackColor = on ? PageStyle.Ink700 : PageStyle.Subtle;
            }
        }

        private void OpenSelectedWorkout()
        {
            if (_lists[0].SelectedItems.Count == 0) { return; }
            using (var dialog = new WorkoutViewDialog((WorkoutLog)_lists[0].SelectedItems[0].Tag))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        private static string WithWhom(WorkoutLog w)
        {
            if (w.TrainerId == null) { return "On my own"; }
            TrainerRecord t = TrainingData.FindTrainer(w.TrainerId);
            return t != null ? t.Name : w.TrainerId;
        }

        private void Refill()
        {
            if (_memberId == null)
            {
                return;
            }
            MemberStats s = TrainingData.StatsFor(_memberId);
            _stat[0].Text = s.Attended.ToString(CultureInfo.InvariantCulture);
            _stat[1].Text = s.RateText;
            _stat[2].Text = s.Workouts.ToString(CultureInfo.InvariantCulture);
            _stat[3].Text = s.Volume.ToString("#,##0", CultureInfo.InvariantCulture) + " kg";

            List<WorkoutLog> logs = TrainingData.Workouts.Where(w => w.MemberId == _memberId).OrderBy(w => w.Date).ToList();
            // only workouts with weights show in the chart (a bodyweight-only workout has no kilograms lifted)
            List<WorkoutLog> weighted = logs.Where(w => w.Volume > 0).ToList();
            _chart.Points = weighted.Skip(Math.Max(0, weighted.Count - 8))
                .Select(w => new BarPoint { Label = w.Date.ToString("MMM d", CultureInfo.InvariantCulture), Value = w.Volume }).ToList();

            // workouts, newest first
            _lists[0].BeginUpdate();
            _lists[0].Items.Clear();
            foreach (WorkoutLog w in Enumerable.Reverse(logs))
            {
                var item = new ListViewItem(PageStyle.Date(w.Date)) { Tag = w };
                item.SubItems.Add(w.Title);
                item.SubItems.Add(WithWhom(w));
                item.SubItems.Add(TrainingData.VolumeText(w.Volume));
                _lists[0].Items.Add(item);
            }
            _lists[0].EndUpdate();

            // attendance history (every session, newest first)
            _lists[1].BeginUpdate();
            _lists[1].Items.Clear();
            foreach (BookingRecord b in TrainingData.Bookings.Where(x => x.MemberId == _memberId).OrderByDescending(x => x.Start))
            {
                TrainerRecord t = TrainingData.FindTrainer(b.TrainerId);
                var item = new ListViewItem(PageStyle.DateTimeText(b.Start)) { Tag = b };
                item.SubItems.Add(t != null ? t.Name : b.TrainerId);
                item.SubItems.Add(TrainingData.SessionStatus(b));
                _lists[1].Items.Add(item);
            }
            _lists[1].EndUpdate();

            // personal bests
            _lists[2].BeginUpdate();
            _lists[2].Items.Clear();
            foreach (PersonalBest p in TrainingData.PersonalBests(_memberId))
            {
                var item = new ListViewItem(p.Exercise);
                item.SubItems.Add(p.WeightKg > 0 ? p.WeightKg.ToString("0.##", CultureInfo.InvariantCulture) + " kg x " + p.Reps : p.Reps + " reps");
                item.SubItems.Add(PageStyle.Date(p.Date));
                _lists[2].Items.Add(item);
            }
            _lists[2].EndUpdate();

            // milestones, newest first
            _lists[3].BeginUpdate();
            _lists[3].Items.Clear();
            foreach (Milestone m in TrainingData.Milestones.Where(x => x.MemberId == _memberId).OrderByDescending(x => x.Date))
            {
                var item = new ListViewItem(PageStyle.Date(m.Date));
                item.SubItems.Add(string.IsNullOrEmpty(m.Detail) ? m.Title : m.Title + "  -  " + m.Detail);
                item.SubItems.Add(m.AddedBy);
                _lists[3].Items.Add(item);
            }
            _lists[3].EndUpdate();
        }
    }

    // ================================================================== dialogs

    internal static class DialogKit
    {
        public static Label Caption(string text, int x, int y, int w)
        {
            Label l = PageStyle.MakeLabel(text, PageStyle.BodyStrong(13), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.SetBounds(x, y, w, PageStyle.S(22));
            return l;
        }

        public static Form Prepare(Form f, string title)
        {
            f.AutoScaleMode = AutoScaleMode.None;
            f.Text = title;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.ShowInTaskbar = false;
            f.StartPosition = FormStartPosition.CenterParent;
            f.BackColor = Color.White;
            return f;
        }

        public static Label Title(Form f, string text, int x, int y, int w)
        {
            Label l = PageStyle.MakeLabel(text, PageStyle.Display(28), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.SetBounds(x, y, w, PageStyle.S(44));
            f.Controls.Add(l);
            return l;
        }

        public static bool TryDecimal(string text, out decimal value)
        {
            return decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out value) ||
                   decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
        }
    }

    /// <summary>Log a workout: title, date, exercises (sets, reps, weight) and notes. Used by trainers and members.</summary>
    internal sealed class WorkoutDialog : Form
    {
        private sealed class SessionChoice
        {
            public BookingRecord Booking;
            public string Text;
            public override string ToString() { return Text; }
        }

        private readonly string _memberId;
        private readonly TrainerRecord _trainer;
        private readonly TextBox _title, _notes;
        private readonly DateTimePicker _date;
        private readonly ComboBox _session;
        private readonly DataGridView _grid;
        private readonly Label _error;
        private ComboBox _area, _group, _exercise, _quick, _sets, _reps, _weight;
        private Label _pickHint;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal WorkoutLog Result { get; private set; }

        /// <param name="trainer">the trainer logging it, or null when the member logs their own workout</param>
        /// <param name="booking">the session to link it to (trainer mode), or null</param>
        public WorkoutDialog(string memberId, TrainerRecord trainer, BookingRecord booking)
        {
            _memberId = memberId;
            _trainer = trainer;
            DialogKit.Prepare(this, trainer != null ? "Log workout" : "Log my workout");

            int pad = PageStyle.S(28), w = PageStyle.S(600), y = pad;
            DialogKit.Title(this, trainer != null ? "LOG WORKOUT" : "LOG MY WORKOUT", pad, y, w);
            y += PageStyle.S(48);

            if (trainer != null)
            {
                Label who = PageStyle.MakeLabel("Client:  " + TrainingData.MemberName(memberId), PageStyle.BodyStrong(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                who.SetBounds(pad, y - PageStyle.S(6), w, PageStyle.S(24));
                Controls.Add(who);
                y += PageStyle.S(26);
            }

            Controls.Add(DialogKit.Caption("Workout name", pad, y, w));
            y += PageStyle.S(24);
            _title = new TextBox { Font = PageStyle.Body(15), BorderStyle = BorderStyle.FixedSingle, Location = new Point(pad, y), Width = w };
            Controls.Add(_title);
            y += _title.PreferredHeight + PageStyle.S(12);

            int half = (w - PageStyle.S(16)) / 2;
            Controls.Add(DialogKit.Caption("Date", pad, y, half));
            _date = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "MMM d, yyyy", Font = PageStyle.Body(15), Location = new Point(pad, y + PageStyle.S(24)), Width = half, Value = DateTime.Today };
            Controls.Add(_date);
            if (trainer != null)
            {
                Controls.Add(DialogKit.Caption("Session it belongs to", pad + half + PageStyle.S(16), y, half));
                _session = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(14), Location = new Point(pad + half + PageStyle.S(16), y + PageStyle.S(24)), Width = half };
                _session.Items.Add(new SessionChoice { Booking = null, Text = "Not linked to a session" });
                var choices = TrainingData.UnloggedSessions(memberId, trainer.Id);
                if (booking != null && !choices.Contains(booking) && !TrainingData.HasWorkout(booking))
                {
                    choices.Insert(0, booking);
                }
                foreach (BookingRecord b in choices)
                {
                    _session.Items.Add(new SessionChoice { Booking = b, Text = PageStyle.DateTimeText(b.Start) });
                }
                _session.SelectedIndex = 0;
                if (booking != null)
                {
                    for (int i = 0; i < _session.Items.Count; i++)
                    {
                        if (((SessionChoice)_session.Items[i]).Booking == booking) { _session.SelectedIndex = i; }
                    }
                }
                _session.SelectedIndexChanged += delegate
                {
                    BookingRecord chosen = ((SessionChoice)_session.SelectedItem).Booking;
                    if (chosen != null) { _date.Value = chosen.Start.Date; }
                };
                Controls.Add(_session);
                if (booking != null) { _date.Value = booking.Start.Date; }
            }
            y += PageStyle.S(24) + _date.Height + PageStyle.S(14);

            // ---- quick picker: body area -> muscle group -> exercise, then sets / reps / weight, then Add
            Controls.Add(DialogKit.Caption("Add an exercise: pick it, choose sets, reps and weight, then press Add", pad, y, w));
            y += PageStyle.S(26);
            int gap = PageStyle.S(10);
            int third = (w - gap * 2) / 3;
            Controls.Add(DialogKit.Caption("Body area", pad, y, third));
            Controls.Add(DialogKit.Caption("Muscle group", pad + third + gap, y, third));
            Controls.Add(DialogKit.Caption("Exercise", pad + (third + gap) * 2, y, third));
            y += PageStyle.S(24);
            _area = MakeCombo(ComboBoxStyle.DropDownList, pad, y, third);
            _group = MakeCombo(ComboBoxStyle.DropDownList, pad + third + gap, y, third);
            _exercise = MakeCombo(ComboBoxStyle.DropDown, pad + (third + gap) * 2, y, third);   // can also type your own
            _exercise.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            _exercise.AutoCompleteSource = AutoCompleteSource.ListItems;
            Controls.Add(_area);
            Controls.Add(_group);
            Controls.Add(_exercise);
            y += _area.Height + PageStyle.S(10);

            int quickW = PageStyle.S(150), setsW = PageStyle.S(80), repsW = PageStyle.S(80), kgW = PageStyle.S(110);
            int x2 = pad;
            Controls.Add(DialogKit.Caption("Quick sets", x2, y, quickW));
            _quick = MakeCombo(ComboBoxStyle.DropDownList, x2, y + PageStyle.S(24), quickW);
            x2 += quickW + gap;
            Controls.Add(DialogKit.Caption("Sets", x2, y, setsW));
            _sets = MakeCombo(ComboBoxStyle.DropDown, x2, y + PageStyle.S(24), setsW);
            x2 += setsW + gap;
            Controls.Add(DialogKit.Caption("Reps", x2, y, repsW));
            _reps = MakeCombo(ComboBoxStyle.DropDown, x2, y + PageStyle.S(24), repsW);
            x2 += repsW + gap;
            Controls.Add(DialogKit.Caption("Weight (kg)", x2, y, kgW));
            _weight = MakeCombo(ComboBoxStyle.DropDown, x2, y + PageStyle.S(24), kgW);
            x2 += kgW + gap;
            Button addPicked = PageStyle.MakeButton("+ Add", true);
            addPicked.SetBounds(x2, y + PageStyle.S(24), pad + w - x2, _quick.Height);
            addPicked.Click += delegate { AddPicked(); };
            Controls.Add(_quick);
            Controls.Add(_sets);
            Controls.Add(_reps);
            Controls.Add(_weight);
            Controls.Add(addPicked);
            y += PageStyle.S(24) + _quick.Height + PageStyle.S(6);

            _pickHint = PageStyle.MakeLabel("", PageStyle.Body(12), PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            _pickHint.AutoEllipsis = false;
            _pickHint.SetBounds(pad, y, w, PageStyle.S(36));
            Controls.Add(_pickHint);
            ShowHint(null);
            y += PageStyle.S(40);

            foreach (string a in ExerciseCatalog.Areas) { _area.Items.Add(a); }
            foreach (string q in new[] { "3 x 12", "3 x 10", "3 x 8", "3 x 15", "4 x 12", "4 x 10", "4 x 8", "5 x 5", "5 x 3", "2 x 20", "1 x 20" }) { _quick.Items.Add(q); }
            for (int i = 1; i <= 10; i++) { _sets.Items.Add(i.ToString()); }
            for (int i = 1; i <= 30; i++) { _reps.Items.Add(i.ToString()); }
            foreach (string r in new[] { "40", "50", "60" }) { _reps.Items.Add(r); }
            foreach (string k in new[] { "0", "2.5", "5", "7.5", "10", "12.5", "15", "17.5", "20", "25", "30", "35", "40", "45", "50", "60", "70", "80", "90", "100", "120", "140" }) { _weight.Items.Add(k); }
            _sets.Text = "3";
            _reps.Text = "12";
            _weight.Text = "0";
            _area.SelectedIndexChanged += delegate { FillGroups(); };
            _group.SelectedIndexChanged += delegate { FillExercises(); };
            _quick.SelectedIndexChanged += delegate { ApplyQuickSets(); };
            _area.SelectedIndex = 0;   // fills the muscle groups and exercises

            Controls.Add(DialogKit.Caption("Your exercises (click a row, then Remove to delete it)", pad, y, w));
            y += PageStyle.S(24);
            _grid = new DataGridView
            {
                Location = new Point(pad, y),
                Size = new Size(w, PageStyle.S(140)),
                AllowUserToAddRows = true,
                AllowUserToDeleteRows = true,
                AllowUserToResizeRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                RowHeadersVisible = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = PageStyle.S(30),
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Font = PageStyle.Body(13),
                GridColor = PageStyle.Border
            };
            _grid.RowTemplate.Height = PageStyle.S(28);
            _grid.ColumnHeadersDefaultCellStyle.BackColor = PageStyle.Subtle;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = PageStyle.TextMuted;
            _grid.ColumnHeadersDefaultCellStyle.Font = PageStyle.BodyStrong(11);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Exercise", FillWeight = 46 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Sets", FillWeight = 14 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Reps", FillWeight = 14 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Weight (kg)", FillWeight = 26 });
            Controls.Add(_grid);
            y += _grid.Height + PageStyle.S(8);

            Button removeRows = PageStyle.MakeButton("Remove selected", false);
            removeRows.SetBounds(pad, y, PageStyle.S(180), PageStyle.S(36));
            removeRows.Click += delegate { RemoveSelectedRows(); };
            Button clearRows = PageStyle.MakeButton("Clear all", false);
            clearRows.SetBounds(pad + PageStyle.S(192), y, PageStyle.S(120), PageStyle.S(36));
            clearRows.Click += delegate { ClearAllRows(); };
            Controls.Add(removeRows);
            Controls.Add(clearRows);
            y += PageStyle.S(36) + PageStyle.S(12);

            Controls.Add(DialogKit.Caption("Notes (optional)", pad, y, w));
            y += PageStyle.S(24);
            _notes = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                Font = PageStyle.Body(14),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(pad, y),
                Size = new Size(w, PageStyle.S(64))
            };
            Controls.Add(_notes);
            y += _notes.Height + PageStyle.S(6);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y += PageStyle.S(30);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton("Save workout", true);
            int bw = (w - PageStyle.S(12)) / 2;
            cancel.SetBounds(pad, y, bw, PageStyle.S(48));
            save.SetBounds(pad + bw + PageStyle.S(12), y, bw, PageStyle.S(48));
            save.Click += SaveClicked;
            Controls.Add(cancel);
            Controls.Add(save);
            y += PageStyle.S(48) + pad;

            CancelButton = cancel;
            AutoScroll = true;   // the dialog is tall now: it scrolls on small screens
            int maxHeight = Screen.PrimaryScreen.WorkingArea.Height - PageStyle.S(80);
            bool scrolls = y > maxHeight;
            ClientSize = new Size(pad * 2 + w + (scrolls ? SystemInformation.VerticalScrollBarWidth : 0), Math.Min(y, maxHeight));
        }

        private static ComboBox MakeCombo(ComboBoxStyle style, int x, int y, int width)
        {
            return new ComboBox { DropDownStyle = style, Font = PageStyle.Body(14), Location = new Point(x, y), Width = width };
        }

        private void FillGroups()
        {
            _group.Items.Clear();
            foreach (string g in ExerciseCatalog.Groups(_area.Text)) { _group.Items.Add(g); }
            _group.SelectedIndex = 0;   // "All" (this fills the exercises)
        }

        private void FillExercises()
        {
            _exercise.Items.Clear();
            foreach (string e in ExerciseCatalog.Exercises(_area.Text, _group.Text)) { _exercise.Items.Add(e); }
            _exercise.Text = "";
        }

        /// <summary>"3 x 12" in the Quick sets list fills the Sets and Reps boxes.</summary>
        private void ApplyQuickSets()
        {
            string[] parts = (_quick.Text ?? "").Split(new[] { 'x' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2)
            {
                _sets.Text = parts[0].Trim();
                _reps.Text = parts[1].Trim();
            }
        }

        private void ShowHint(string error)
        {
            if (error == null)
            {
                _pickHint.ForeColor = PageStyle.TextMuted;
                _pickHint.Text = "Cardio: use 1 set and the minutes as reps. Add the same exercise again to log a different sets, reps or weight (for example a warm-up and a heavy set).";
            }
            else
            {
                _pickHint.ForeColor = PageStyle.Danger;
                _pickHint.Text = error;
            }
        }

        /// <summary>Checks the picker and adds one row to the exercise list.</summary>
        private void AddPicked()
        {
            string name = (_exercise.Text ?? "").Trim();
            int s, r;
            decimal kg;
            if (name.Length == 0)
            {
                ShowHint("Pick an exercise from the list, or type its name.");
                _exercise.Focus();
                return;
            }
            if (!int.TryParse((_sets.Text ?? "").Trim(), out s) || s < 1 || s > 50)
            {
                ShowHint("Sets must be a whole number from 1 to 50.");
                _sets.Focus();
                return;
            }
            if (!int.TryParse((_reps.Text ?? "").Trim(), out r) || r < 1 || r > 500)
            {
                ShowHint("Reps must be a whole number from 1 to 500.");
                _reps.Focus();
                return;
            }
            string kgText = (_weight.Text ?? "").Trim();
            if (kgText.Length == 0) { kgText = "0"; }
            if (!DialogKit.TryDecimal(kgText, out kg) || kg < 0m || kg > 1000m)
            {
                ShowHint("Weight must be a number of kilograms (use 0 for bodyweight).");
                _weight.Focus();
                return;
            }

            _grid.EndEdit();
            _grid.Rows.Add(name, s.ToString(), r.ToString(), kgText);
            _grid.ClearSelection();
            int last = _grid.Rows.Count - 2;   // the last row is the empty "new row"
            if (last >= 0)
            {
                _grid.Rows[last].Selected = true;
                try { _grid.FirstDisplayedScrollingRowIndex = last; } catch (InvalidOperationException) { }
            }
            _error.Text = "";
            ShowHint(null);
            _exercise.Text = "";
            _exercise.Focus();
        }

        /// <summary>Removes the selected exercise rows (a wrong entry).</summary>
        private void RemoveSelectedRows()
        {
            _grid.EndEdit();
            var rows = new List<DataGridViewRow>();
            foreach (DataGridViewRow row in _grid.SelectedRows)
            {
                if (!row.IsNewRow) { rows.Add(row); }
            }
            if (rows.Count == 0 && _grid.CurrentRow != null && !_grid.CurrentRow.IsNewRow)
            {
                rows.Add(_grid.CurrentRow);
            }
            if (rows.Count == 0)
            {
                ShowHint("Click the exercise you want to remove, then press Remove selected.");
                return;
            }
            foreach (DataGridViewRow row in rows) { _grid.Rows.Remove(row); }
            _error.Text = "";
            ShowHint(null);
        }

        private void ClearAllRows()
        {
            _grid.EndEdit();
            if (_grid.Rows.Count <= 1) { return; }
            if (MessageBox.Show(this, "Remove all exercises from this workout?", "Clear all",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _grid.Rows.Clear();
            }
        }

        private static string CellText(DataGridViewRow row, int i)
        {
            return (Convert.ToString(row.Cells[i].Value) ?? "").Trim();
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            string title = _title.Text.Trim();
            if (title.Length == 0)
            {
                _error.Text = "Give the workout a name, for example Upper body strength.";
                _title.Focus();
                return;
            }

            var exercises = new List<ExerciseEntry>();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.IsNewRow) { continue; }
                string name = CellText(row, 0), sets = CellText(row, 1), reps = CellText(row, 2), kg = CellText(row, 3);
                if (name.Length == 0 && sets.Length == 0 && reps.Length == 0 && kg.Length == 0) { continue; }

                int s, r;
                decimal weight = 0m;
                if (name.Length == 0)
                {
                    _error.Text = "Every exercise needs a name.";
                    return;
                }
                if (!int.TryParse(sets, out s) || s < 1 || s > 50)
                {
                    _error.Text = "Sets for \"" + name + "\" must be a whole number from 1 to 50.";
                    return;
                }
                if (!int.TryParse(reps, out r) || r < 1 || r > 500)
                {
                    _error.Text = "Reps for \"" + name + "\" must be a whole number from 1 to 500.";
                    return;
                }
                if (kg.Length > 0 && (!DialogKit.TryDecimal(kg, out weight) || weight < 0m || weight > 1000m))
                {
                    _error.Text = "Weight for \"" + name + "\" must be a number of kilograms (use 0 for bodyweight).";
                    return;
                }
                exercises.Add(new ExerciseEntry { Name = name, Sets = s, Reps = r, WeightKg = weight });
            }
            if (exercises.Count == 0)
            {
                _error.Text = "Add at least one exercise.";
                return;
            }

            BookingRecord linked = _session != null ? ((SessionChoice)_session.SelectedItem).Booking : null;
            var log = new WorkoutLog
            {
                MemberId = _memberId,
                TrainerId = _trainer != null ? _trainer.Id : null,
                BookingId = linked != null ? linked.Id : null,
                Date = _date.Value.Date,
                Title = title,
                Notes = _notes.Text.Trim(),
                LoggedBy = _trainer != null ? "Trainer" : "Member",
                Exercises = exercises
            };
            Result = TrainingData.AddWorkout(log);
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Add a fitness milestone for a member.</summary>
    internal sealed class MilestoneDialog : Form
    {
        private readonly string _memberId, _addedBy;
        private readonly TextBox _title, _detail;
        private readonly DateTimePicker _date;
        private readonly Label _error;

        public MilestoneDialog(string memberId, string addedBy)
        {
            _memberId = memberId;
            _addedBy = addedBy;
            DialogKit.Prepare(this, "Add milestone");

            int pad = PageStyle.S(28), w = PageStyle.S(420), y = pad;
            DialogKit.Title(this, "ADD MILESTONE", pad, y, w);
            y += PageStyle.S(52);

            Controls.Add(DialogKit.Caption("What was achieved?", pad, y, w));
            y += PageStyle.S(24);
            _title = new TextBox { Font = PageStyle.Body(15), BorderStyle = BorderStyle.FixedSingle, Location = new Point(pad, y), Width = w };
            Controls.Add(_title);
            y += _title.PreferredHeight + PageStyle.S(14);

            Controls.Add(DialogKit.Caption("Details (optional)", pad, y, w));
            y += PageStyle.S(24);
            _detail = new TextBox { Font = PageStyle.Body(15), BorderStyle = BorderStyle.FixedSingle, Location = new Point(pad, y), Width = w };
            Controls.Add(_detail);
            y += _detail.PreferredHeight + PageStyle.S(14);

            Controls.Add(DialogKit.Caption("Date", pad, y, w));
            y += PageStyle.S(24);
            _date = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "MMM d, yyyy", Font = PageStyle.Body(15), Location = new Point(pad, y), Width = w, Value = DateTime.Today };
            Controls.Add(_date);
            y += _date.Height + PageStyle.S(10);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y += PageStyle.S(30);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton("Add milestone", true);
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
            string title = _title.Text.Trim();
            if (title.Length == 0)
            {
                _error.Text = "Describe what was achieved.";
                _title.Focus();
                return;
            }
            TrainingData.AddMilestone(_memberId, title, _detail.Text.Trim(), _date.Value.Date, _addedBy);
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Read-only view of one logged workout.</summary>
    internal sealed class WorkoutViewDialog : Form
    {
        public WorkoutViewDialog(WorkoutLog log)
        {
            DialogKit.Prepare(this, "Workout");
            int pad = PageStyle.S(28), w = PageStyle.S(520), y = pad;

            DialogKit.Title(this, (log.Title ?? "").ToUpperInvariant(), pad, y, w);
            y += PageStyle.S(46);

            string by = log.TrainerId != null && TrainingData.FindTrainer(log.TrainerId) != null
                ? "with " + TrainingData.FindTrainer(log.TrainerId).Name
                : "logged by the member";
            Label sub = PageStyle.MakeLabel(PageStyle.Date(log.Date) + "  -  " + by, PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            sub.SetBounds(pad, y, w, PageStyle.S(26));
            Controls.Add(sub);
            y += PageStyle.S(36);

            var list = new ListView { Location = new Point(pad, y), Size = new Size(w, PageStyle.S(40) + log.Exercises.Count * PageStyle.S(40)) };
            list.Columns.Add("Exercise", PageStyle.S(220));
            list.Columns.Add("Sets x reps", PageStyle.S(130), HorizontalAlignment.Right);
            list.Columns.Add("Weight", PageStyle.S(150), HorizontalAlignment.Right);
            ListStyler.Apply(list, -1);
            foreach (ExerciseEntry e in log.Exercises)
            {
                var item = new ListViewItem(e.Name);
                item.SubItems.Add(e.Sets + " x " + e.Reps);
                item.SubItems.Add(e.WeightKg > 0 ? e.WeightKg.ToString("0.##", CultureInfo.InvariantCulture) + " kg" : "Bodyweight");
                list.Items.Add(item);
            }
            Controls.Add(list);
            y += list.Height + PageStyle.S(12);

            Label volume = PageStyle.MakeLabel("Total volume:  " + TrainingData.VolumeText(log.Volume), PageStyle.BodyStrong(14), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            volume.SetBounds(pad, y, w, PageStyle.S(26));
            Controls.Add(volume);
            y += PageStyle.S(32);

            if (!string.IsNullOrEmpty(log.Notes))
            {
                Label notes = PageStyle.MakeLabel("Notes:  " + log.Notes, PageStyle.Body(14), PageStyle.TextPrimary, Color.White, ContentAlignment.TopLeft);
                notes.AutoEllipsis = false;
                notes.SetBounds(pad, y, w, PageStyle.S(52));
                Controls.Add(notes);
                y += PageStyle.S(58);
            }

            Button close = PageStyle.MakeButton("Close", true);
            close.DialogResult = DialogResult.OK;
            close.SetBounds(pad, y, w, PageStyle.S(48));
            Controls.Add(close);
            y += PageStyle.S(48) + pad;

            AcceptButton = close;
            CancelButton = close;
            ClientSize = new Size(pad * 2 + w, y);
        }
    }

    // ================================================================== window frame shared by both portals

    internal sealed class NavEntry
    {
        public string Text;
        public bool IsSection;
        public Func<Control> Create;

        public static NavEntry Section(string text) { return new NavEntry { Text = text, IsSection = true }; }

        public static NavEntry Page(string text, Func<Control> create) { return new NavEntry { Text = text, Create = create }; }
    }

    /// <summary>Dark sidebar (sections and pages, the user and Sign out) plus a content area. Used by the member and trainer windows.</summary>
    internal class PortalShell : Form
    {
        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<NavEntry> _pages = new List<NavEntry>();
        private Panel _content;
        private Control _page;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool SignedOut { get; private set; }

        protected void Build(string windowTitle, string displayName, string roleLine, IList<NavEntry> entries)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = windowTitle;
            BackColor = PageStyle.Page;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(PageStyle.S(1000), PageStyle.S(640));
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(PageStyle.S(1280), area.Width - 40), Math.Min(PageStyle.S(800), area.Height - 80));
            Color onDarkMuted = ColorTranslator.FromHtml("#B4B8C4");

            var sidebar = new Panel { Dock = DockStyle.Left, Width = PageStyle.S(220), BackColor = PageStyle.Ink900 };
            Label brand = PageStyle.MakeLabel("FITDESK CENTRAL", PageStyle.Display(18), Color.White, PageStyle.Ink900, ContentAlignment.MiddleLeft);
            brand.AutoEllipsis = false;
            brand.SetBounds(PageStyle.S(20), PageStyle.S(26), PageStyle.S(200), PageStyle.S(36));
            sidebar.Controls.Add(brand);

            int y = PageStyle.S(96);
            bool first = true;
            foreach (NavEntry entry in entries)
            {
                if (entry.IsSection)
                {
                    if (!first) { y += PageStyle.S(10); }
                    Label caption = PageStyle.MakeLabel(entry.Text.ToUpperInvariant(), PageStyle.BodyStrong(11), PageStyle.TextMuted, PageStyle.Ink900, ContentAlignment.MiddleLeft);
                    caption.SetBounds(PageStyle.S(24), y, PageStyle.S(180), PageStyle.S(22));
                    sidebar.Controls.Add(caption);
                    y += PageStyle.S(26);
                }
                else
                {
                    int index = _pages.Count;
                    _pages.Add(entry);
                    var b = new Button
                    {
                        Text = entry.Text,
                        Location = new Point(PageStyle.S(14), y),
                        Size = new Size(PageStyle.S(192), PageStyle.S(42)),
                        FlatStyle = FlatStyle.Flat,
                        Font = PageStyle.BodyStrong(14),
                        TextAlign = ContentAlignment.MiddleLeft,
                        Padding = new Padding(PageStyle.S(14), 0, 0, 0),
                        UseVisualStyleBackColor = false,
                        Cursor = Cursors.Hand
                    };
                    b.FlatAppearance.BorderSize = 0;
                    b.FlatAppearance.MouseOverBackColor = PageStyle.Ink700;
                    b.FlatAppearance.MouseDownBackColor = PageStyle.Ink700;
                    b.Click += delegate { ShowPage(index); };
                    _buttons.Add(b);
                    sidebar.Controls.Add(b);
                    y += PageStyle.S(44);
                }
                first = false;
            }

            var avatar = new AvatarBox { BackColor = PageStyle.Ink900, Size = new Size(PageStyle.S(44), PageStyle.S(44)), Font = PageStyle.Display(16), Initials = InitialsOf(displayName) };
            Label who = PageStyle.MakeLabel(displayName, PageStyle.BodyStrong(14), Color.White, PageStyle.Ink900, ContentAlignment.MiddleLeft);
            Label role = PageStyle.MakeLabel(roleLine, PageStyle.Body(12), onDarkMuted, PageStyle.Ink900, ContentAlignment.MiddleLeft);
            var signOut = new LinkLabel
            {
                Text = "Sign out",
                AutoSize = true,
                Font = PageStyle.BodyStrong(13),
                BackColor = PageStyle.Ink900,
                LinkColor = PageStyle.OrangeBright,
                ActiveLinkColor = PageStyle.Orange,
                VisitedLinkColor = PageStyle.OrangeBright,
                LinkBehavior = LinkBehavior.HoverUnderline
            };
            signOut.LinkClicked += delegate
            {
                SignedOut = true;
                Close();
            };
            sidebar.Controls.Add(avatar);
            sidebar.Controls.Add(who);
            sidebar.Controls.Add(role);
            sidebar.Controls.Add(signOut);
            Action layoutBottom = delegate
            {
                int bottom = sidebar.ClientSize.Height;
                avatar.Location = new Point(PageStyle.S(18), bottom - PageStyle.S(110));
                who.SetBounds(PageStyle.S(70), bottom - PageStyle.S(112), PageStyle.S(140), PageStyle.S(24));
                role.SetBounds(PageStyle.S(70), bottom - PageStyle.S(88), PageStyle.S(140), PageStyle.S(22));
                signOut.Location = new Point(PageStyle.S(70), bottom - PageStyle.S(60));
            };
            sidebar.Resize += delegate { layoutBottom(); };

            _content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page };
            Controls.Add(_content); // Fill first, then Left
            Controls.Add(sidebar);
            layoutBottom();

            ShowPage(0);
        }

        private static string InitialsOf(string name)
        {
            string[] p = (name ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return p.Length == 0 ? "?" : p.Length == 1 ? p[0].Substring(0, 1).ToUpperInvariant() : (p[0].Substring(0, 1) + p[1].Substring(0, 1)).ToUpperInvariant();
        }

        internal void ShowPage(int index)
        {
            if (index < 0 || index >= _pages.Count)
            {
                return;
            }
            if (_page != null)
            {
                _content.Controls.Remove(_page);
                _page.Dispose(); // the page stops listening for data changes
                _page = null;
            }
            _page = _pages[index].Create();
            _page.Dock = DockStyle.Fill;
            _content.Controls.Add(_page);

            Color onDarkMuted = ColorTranslator.FromHtml("#B4B8C4");
            for (int i = 0; i < _buttons.Count; i++)
            {
                bool on = i == index;
                _buttons[i].BackColor = on ? PageStyle.Ink700 : PageStyle.Ink900;
                _buttons[i].ForeColor = on ? Color.White : onDarkMuted;
            }
        }
    }
}