// FitDesk Central - Members and Billing pages (standalone, single file).
//
// Add this ONE file to the project. It does not use any of your other classes, so it cannot clash with them.
// Everything is built in code (no designer, no .resx) and lives in the namespace FitDeskCentral.Pages.
//
// Show a page on the right side of your Check-in form, beside the sidebar (see PageHost below):
//     FitDeskCentral.Pages.PageHost.Show(this, new FitDeskCentral.Pages.MembersPage());   // sidebar "Members"
//     FitDeskCentral.Pages.PageHost.Show(this, new FitDeskCentral.Pages.BillingPage());   // sidebar "Billing"
//     FitDeskCentral.Pages.PageHost.Show(this, new FitDeskCentral.Pages.PlansPage());     // sidebar "Plans"
//     FitDeskCentral.Pages.PageHost.Close(this);                                          // sidebar "Check-in"
//
// To try the pages by themselves, run (for example from Program.Main):
//     Application.Run(new FitDeskCentral.Pages.PagesPreviewForm());
//
// If the build says a type "already contains a definition" (for example MembersPage), your project already
// has a class with that name: rename the one in this file.
//
// NOTE: the data here (PageData) is in-memory sample data. It is NOT shared with your Check-in screen yet.
// When you are ready, we replace PageData with the real database and both screens read the same members.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace FitDeskCentral.Pages
{
    // ================================================================== data

    internal enum MemberStatus
    {
        Active,
        ExpiringSoon,
        Expired
    }

    internal sealed class MemberRecord
    {
        public string Id;
        public string Name;
        public string Phone;
        public string Email;
        public string Plan;
        public DateTime ValidUntil;
    }

    internal sealed class PlanRecord
    {
        public string Name;     // "Gold Monthly" (members and payments refer to a plan by this name)
        public string Tier;     // "Gold"
        public int Months;      // 1, 3 or 12
        public decimal Price;   // price for the whole period, in pesos
        public string Benefits; // one benefit per line
        public bool Active;     // false = hidden: members keep it, but it cannot be sold any more
    }

    internal sealed class PaymentRecord
    {
        public string Receipt;
        public DateTime When;
        public string MemberId;
        public string MemberName;
        public string Plan;
        public decimal Amount;
        public string Method;
        public string Status;
    }

    /// <summary>In-memory sample data and the business rules (status, renewal, totals).</summary>
    internal static class PageData
    {
        public static readonly List<PlanRecord> Plans = new List<PlanRecord>();

        /// <summary>Names of the plans that can be sold right now (hidden plans are left out).</summary>
        public static string[] PlanNames
        {
            get { return Plans.Where(p => p.Active).Select(p => p.Name).ToArray(); }
        }

        public static readonly string[] PaymentMethods = { "Cash", "GCash", "Maya", "Credit/debit card", "Bank transfer" };

        public static readonly List<MemberRecord> Members = new List<MemberRecord>();
        public static readonly List<PaymentRecord> Payments = new List<PaymentRecord>();

        private static int _receiptCounter = 1000;

        /// <summary>After loading from MongoDB: the next receipt continues after the highest saved one.</summary>
        internal static void SetReceiptCounter(int highest)
        {
            if (highest > _receiptCounter) { _receiptCounter = highest; }
        }

        /// <summary>IDs of members that were added on the Members page (they do not exist in the Check-in data).</summary>
        private static readonly HashSet<string> _pageOnlyIds = new HashSet<string>();
        private static readonly HashSet<string> _deletedIds = new HashSet<string>();   // IDs of deleted members: never reused

        internal static void RememberDeletedId(string id)
        {
            _deletedIds.Add(id);
        }

        /// <summary>Raised after any change so open pages can refresh themselves.</summary>
        public static event EventHandler Changed;

        private static void RaiseChanged()
        {
            EventHandler handler = Changed;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        // ---------------------------------------------------------- rules

        public static PlanRecord FindPlan(string name)
        {
            return Plans.FirstOrDefault(p => p.Name == name);
        }

        /// <summary>Price in pesos for the whole plan period. Edit it on the Plans page.</summary>
        public static decimal PriceOf(string plan)
        {
            PlanRecord p = FindPlan(plan);
            return p != null ? p.Price : 0m;
        }

        public static int MonthsOf(string plan)
        {
            PlanRecord p = FindPlan(plan);
            if (p != null) { return p.Months; }
            if (plan != null && plan.EndsWith("Annual", StringComparison.Ordinal)) { return 12; }
            if (plan != null && plan.EndsWith("Quarterly", StringComparison.Ordinal)) { return 3; }
            return 1;
        }

        public static string PeriodName(int months)
        {
            return months >= 12 ? "Annual" : months >= 3 ? "Quarterly" : "Monthly";
        }

        /// <summary>Members on this plan whose access has not expired.</summary>
        public static int ActiveMembersOn(string plan)
        {
            return Members.Count(m => m.Plan == plan && StatusOf(m) != MemberStatus.Expired);
        }

        public static int ExpiringMembersOn(string plan)
        {
            return Members.Count(m => m.Plan == plan && StatusOf(m) == MemberStatus.ExpiringSoon);
        }

        /// <summary>What the current active members pay per month, added up.</summary>
        public static decimal MonthlyRecurringRevenue()
        {
            return Members
                .Where(m => StatusOf(m) != MemberStatus.Expired && MonthsOf(m.Plan) > 0)
                .Sum(m => PriceOf(m.Plan) / MonthsOf(m.Plan));
        }

        public static int DaysLeft(MemberRecord m)
        {
            return (int)(m.ValidUntil.Date - DateTime.Today).TotalDays;
        }

        public static MemberStatus StatusOf(MemberRecord m)
        {
            int days = DaysLeft(m);
            if (days < 0) { return MemberStatus.Expired; }
            if (days <= 7) { return MemberStatus.ExpiringSoon; }
            return MemberStatus.Active;
        }

        public static string StatusText(MemberStatus s)
        {
            switch (s)
            {
                case MemberStatus.Active: return "Active";
                case MemberStatus.ExpiringSoon: return "Expiring soon";
                default: return "Expired";
            }
        }

        public static string Digits(string text)
        {
            return new string((text ?? "").Where(char.IsDigit).ToArray());
        }

        public static string NextMemberId()
        {
            int max = 4200;
            foreach (MemberRecord m in Members)
            {
                int n;
                if (m.Id != null && m.Id.StartsWith("FD-", StringComparison.Ordinal) &&
                    int.TryParse(m.Id.Substring(3), out n) && n > max)
                {
                    max = n;
                }
            }
            foreach (string deleted in _deletedIds)
            {
                int dn;
                if (deleted != null && deleted.StartsWith("FD-", StringComparison.Ordinal) &&
                    int.TryParse(deleted.Substring(3), out dn) && dn > max)
                {
                    max = dn;
                }
            }
            return "FD-" + (max + 1).ToString("D6", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The new "valid until" date. A member who is still active keeps the days they already paid for
        /// (the new period starts at the current end date). A lapsed member starts again today.
        /// </summary>
        public static DateTime RenewedUntil(MemberRecord m, string plan)
        {
            DateTime start = m.ValidUntil.Date >= DateTime.Today ? m.ValidUntil.Date : DateTime.Today;
            return start.AddMonths(MonthsOf(plan));
        }

        // ---------------------------------------------------------- changes

        public static void AddMember(MemberRecord m)
        {
            Members.Add(m);
            _pageOnlyIds.Add(m.Id);
            DataStore.SaveMember(m);
            RaiseChanged();
        }

        /// <summary>
        /// Replaces the member list with the people from the Check-in screen, so both screens show the same data.
        /// Members that were added on the Members page are kept, and so are emails typed on the pages.
        /// Does not raise Changed (it is a load, not an edit).
        /// </summary>
        public static void LoadMembers(IEnumerable<MemberRecord> source)
        {
            List<MemberRecord> incoming = source.ToList();
            var incomingIds = new HashSet<string>(incoming.Select(m => m.Id));
            Dictionary<string, string> emails = Members
                .Where(m => !string.IsNullOrEmpty(m.Email))
                .GroupBy(m => m.Id)
                .ToDictionary(g => g.Key, g => g.First().Email);
            List<MemberRecord> kept = Members
                .Where(m => _pageOnlyIds.Contains(m.Id) && !incomingIds.Contains(m.Id))
                .ToList();

            foreach (MemberRecord m in incoming)
            {
                string email;
                if (string.IsNullOrEmpty(m.Email) && emails.TryGetValue(m.Id, out email))
                {
                    m.Email = email;
                }
            }

            Members.Clear();
            Members.AddRange(incoming);
            Members.AddRange(kept);
        }

        /// <summary>A member who still has booked trainer sessions cannot be deleted (cancel and refund them first).</summary>
        public static bool CanDeleteMember(MemberRecord m, out string reason)
        {
            reason = null;
            int booked = Training.TrainingData.BookedSessionCount(m.Id);
            if (booked > 0)
            {
                reason = m.Name + " still has " + booked + (booked == 1 ? " booked trainer session." : " booked trainer sessions.") +
                         "\nAsk the trainer to cancel and refund it first, then delete the account.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Deletes the member's account: they disappear from the lists and the Check-in, and they can no longer sign in.
        /// Payments and workouts are kept for the records, and the ID is never given to someone else.
        /// </summary>
        public static void DeleteMember(MemberRecord m)
        {
            string id = m.Id;
            Members.RemoveAll(x => x.Id == id);
            MockData.Members.RemoveAll(x => x.Id == id);
            _pageOnlyIds.Remove(id);
            _deletedIds.Add(id);
            DataStore.MarkMemberDeleted(id);
            AccountStore.Remove(id);
            PhotoStore.Remove(id);
            RaiseChanged();
        }

        public static void UpdateMember(MemberRecord m)
        {
            DataStore.SaveMember(m);
            RaiseChanged(); // the record was edited in place
        }

        public static void AddPlan(PlanRecord plan)
        {
            Plans.Add(plan);
            DataStore.SavePlan(plan);
            RaiseChanged();
        }

        public static void UpdatePlan(PlanRecord plan)
        {
            DataStore.SavePlan(plan);
            RaiseChanged(); // the record was edited in place
        }

        public static PaymentRecord Renew(MemberRecord m, string plan, string method)
        {
            _receiptCounter++;
            var payment = new PaymentRecord
            {
                Receipt = "R-" + _receiptCounter.ToString("D5", CultureInfo.InvariantCulture),
                When = DateTime.Now,
                MemberId = m.Id,
                MemberName = m.Name,
                Plan = plan,
                Amount = PriceOf(plan),
                Method = method,
                Status = "Paid"
            };
            Payments.Add(payment);
            DataStore.SavePayment(payment);
            m.Plan = plan;
            m.ValidUntil = RenewedUntil(m, plan);
            DataStore.SaveMember(m);
            RaiseChanged();
            return payment;
        }

        // ---------------------------------------------------------- totals

        public static decimal CollectedOn(DateTime day)
        {
            return Payments.Where(p => p.Status == "Paid" && p.When.Date == day.Date).Sum(p => p.Amount);
        }

        public static decimal CollectedInMonthOf(DateTime day)
        {
            return Payments
                .Where(p => p.Status == "Paid" && p.When.Year == day.Year && p.When.Month == day.Month)
                .Sum(p => p.Amount);
        }

    }

    // ================================================================== look and feel

    internal static class PageStyle
    {
        public static readonly Color Orange = ColorTranslator.FromHtml("#FF4500");
        public static readonly Color OrangeBright = ColorTranslator.FromHtml("#FF5500");
        public static readonly Color OrangeDark = ColorTranslator.FromHtml("#D93A00");
        public static readonly Color OrangeTint = ColorTranslator.FromHtml("#FDE5DA");
        public static readonly Color Ink900 = ColorTranslator.FromHtml("#0D0D11");
        public static readonly Color Ink700 = ColorTranslator.FromHtml("#1F1F27");
        public static readonly Color TextPrimary = ColorTranslator.FromHtml("#0D0D11");
        public static readonly Color TextMuted = ColorTranslator.FromHtml("#5B6070");
        public static readonly Color Page = ColorTranslator.FromHtml("#F4F5F7");
        public static readonly Color Subtle = ColorTranslator.FromHtml("#ECEEF2");
        public static readonly Color Border = ColorTranslator.FromHtml("#DDE0E6");
        public static readonly Color BorderStrong = ColorTranslator.FromHtml("#8B909C");
        public static readonly Color Danger = ColorTranslator.FromHtml("#C4161C");
        public static readonly Color DangerTint = ColorTranslator.FromHtml("#FDECEC");
        public static readonly Color Green = ColorTranslator.FromHtml("#1E8E3E");
        public static readonly Color GreenTint = ColorTranslator.FromHtml("#E1F2E7");
        public static readonly Color Amber = ColorTranslator.FromHtml("#B26A00");
        public static readonly Color AmberTint = ColorTranslator.FromHtml("#FFF1D6");

        public static readonly float Scale = ReadScale();

        private static readonly HashSet<string> Installed = new HashSet<string>(
            new InstalledFontCollection().Families.Select(f => f.Name),
            StringComparer.OrdinalIgnoreCase);

        public static readonly string DisplayFamily = Pick("Oswald", "Bahnschrift SemiCondensed", "Impact", "Arial Narrow");
        public static readonly string BodyFamily = Pick("Inter", "Segoe UI", "Arial");

        private static float ReadScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                return g.DpiX / 96f;
            }
        }

        private static string Pick(params string[] names)
        {
            foreach (string name in names)
            {
                if (Installed.Contains(name))
                {
                    return name;
                }
            }
            return "Segoe UI";
        }

        /// <summary>Pixels at 100% display scale, converted to the real Windows scale.</summary>
        public static int S(int px) { return (int)Math.Round(px * Scale); }

        public static Font Display(float px) { return new Font(DisplayFamily, px * 0.75f, FontStyle.Bold, GraphicsUnit.Point); }

        public static Font Body(float px) { return new Font(BodyFamily, px * 0.75f, FontStyle.Regular, GraphicsUnit.Point); }

        public static Font BodyStrong(float px) { return new Font(BodyFamily, px * 0.75f, FontStyle.Bold, GraphicsUnit.Point); }

        public static string Money(decimal amount)
        {
            return "\u20B1" + amount.ToString("#,##0.00", CultureInfo.InvariantCulture);
        }

        public static string Date(DateTime d)
        {
            return d.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        }

        public static string DateTimeText(DateTime d)
        {
            return d.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture);
        }

        public static Color StatusColor(string text)
        {
            switch (text)
            {
                case "Active":
                case "Paid":
                case "Completed":
                    return Green;
                case "Expiring soon":
                case "Awaiting attendance":
                    return Amber;
                case "Upcoming":
                    return OrangeDark;
                case "Expired":
                case "Failed":
                case "No-show":
                case "Late cancel (kept)":
                    return Danger;
                case "Hidden":
                case "Refunded":
                case "Cancelled (refunded)":
                    return TextMuted;
                default:
                    return TextPrimary;
            }
        }

        public static Color StatusTint(string text)
        {
            switch (text)
            {
                case "Active":
                case "Paid":
                case "Completed":
                    return GreenTint;
                case "Expiring soon":
                case "Awaiting attendance":
                    return AmberTint;
                case "Upcoming":
                    return OrangeTint;
                case "Expired":
                case "Failed":
                case "No-show":
                case "Late cancel (kept)":
                    return DangerTint;
                default:
                    return Subtle;
            }
        }

        public static Label MakeLabel(string text, Font font, Color fore, Color back, ContentAlignment align)
        {
            return new Label
            {
                Text = text,
                Font = font,
                ForeColor = fore,
                BackColor = back,
                TextAlign = align,
                AutoSize = false,
                AutoEllipsis = true,
                UseMnemonic = false
            };
        }

        public static Button MakeButton(string text, bool primary)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = BodyStrong(14),
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand
            };
            if (primary)
            {
                b.BackColor = OrangeBright;
                b.ForeColor = Ink900;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Orange;
                b.FlatAppearance.MouseDownBackColor = OrangeDark;
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Ink900;
                b.FlatAppearance.BorderSize = 1;
                b.FlatAppearance.BorderColor = BorderStrong;
                b.FlatAppearance.MouseOverBackColor = Subtle;
                b.FlatAppearance.MouseDownBackColor = Border;
            }
            return b;
        }
    }

    /// <summary>White rounded-corner-free card with a thin border.</summary>
    internal sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(PageStyle.Border))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }
    }

    /// <summary>Orange circle with the member's initials.</summary>
    internal sealed class AvatarBox : Control
    {
        private string _initials = "";

        public AvatarBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Font = PageStyle.Display(24);
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal string Initials
        {
            get { return _initials; }
            set { _initials = value ?? ""; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(PageStyle.Orange))
            {
                e.Graphics.FillEllipse(brush, 0, 0, Width - 1, Height - 1);
            }
            TextRenderer.DrawText(e.Graphics, _initials, Font, ClientRectangle, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Small building blocks shared by the pages.</summary>
    internal static class PageParts
    {
        public static Label CardTitle(string text)
        {
            Label l = PageStyle.MakeLabel(text, PageStyle.Display(20), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.Dock = DockStyle.Top;
            l.Height = PageStyle.S(56);
            l.Padding = new Padding(PageStyle.S(16), 0, 0, 0);
            return l;
        }

        public static Label AddStat(TableLayoutPanel table, int column, int columns, string caption, Color valueColor, float valuePx)
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            card.Margin = new Padding(0, 0, column < columns - 1 ? PageStyle.S(16) : 0, 0);
            Label value = PageStyle.MakeLabel("", PageStyle.Display(valuePx), valueColor, Color.White, ContentAlignment.MiddleLeft);
            value.Dock = DockStyle.Fill;
            value.Padding = new Padding(PageStyle.S(16), 0, 0, PageStyle.S(8));
            Label cap = PageStyle.MakeLabel(caption, PageStyle.BodyStrong(12), PageStyle.TextMuted, Color.White, ContentAlignment.BottomLeft);
            cap.Dock = DockStyle.Top;
            cap.Height = PageStyle.S(40);
            cap.Padding = new Padding(PageStyle.S(16), 0, 0, 0);
            card.Controls.Add(value);
            card.Controls.Add(cap);
            table.Controls.Add(card, column, 0);
            return value;
        }

        /// <summary>Page title, subtitle and one primary button on the right.</summary>
        public static Panel MakeHeader(string title, string subtitle, Button action, int actionWidth)
        {
            var header = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(84), BackColor = PageStyle.Page };
            Label t = PageStyle.MakeLabel(title, PageStyle.Display(36), PageStyle.TextPrimary, PageStyle.Page, ContentAlignment.MiddleLeft);
            t.Dock = DockStyle.Top;
            t.Height = PageStyle.S(52);
            Label sub = PageStyle.MakeLabel(subtitle, PageStyle.Body(14), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.MiddleLeft);
            sub.Dock = DockStyle.Fill;
            header.Controls.Add(sub);
            header.Controls.Add(t);
            if (action != null)
            {
                action.Dock = DockStyle.Fill;
                var host = new Panel { Dock = DockStyle.Right, Width = actionWidth, BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(16), PageStyle.S(16), 0, PageStyle.S(16)) };
                host.Controls.Add(action);
                header.Controls.Add(host);
            }
            return header;
        }
    }

    /// <summary>Gives a ListView the same flat look as the rest of the app.</summary>
    internal static class ListStyler
    {
        public static void Apply(ListView lv, int statusColumn)
        {
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.MultiSelect = false;
            lv.HideSelection = false;
            lv.BorderStyle = BorderStyle.None;
            lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lv.BackColor = Color.White;
            lv.Font = PageStyle.Body(14);
            lv.OwnerDraw = true;
            lv.SmallImageList = new ImageList { ImageSize = new Size(1, PageStyle.S(40)) }; // sets the row height

            // The owner-drawn header can stay unpainted until a column changes size, so give it one tiny nudge
            // once the list is on screen.
            lv.HandleCreated += delegate
            {
                lv.BeginInvoke(new Action(delegate
                {
                    if (lv.IsDisposed || lv.Columns.Count == 0) { return; }
                    int w = lv.Columns[0].Width;
                    lv.Columns[0].Width = w + 1;
                    lv.Columns[0].Width = w;
                }));
            };

            PropertyInfo doubleBuffered = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
            if (doubleBuffered != null)
            {
                doubleBuffered.SetValue(lv, true, null);
            }

            Font regular = PageStyle.Body(14);
            Font strong = PageStyle.BodyStrong(14);
            Font header = PageStyle.BodyStrong(11);

            lv.DrawColumnHeader += delegate (object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (var back = new SolidBrush(PageStyle.Subtle))
                {
                    e.Graphics.FillRectangle(back, e.Bounds);
                }
                using (var pen = new Pen(PageStyle.Border))
                {
                    e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                }
                TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                flags |= e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
                TextRenderer.DrawText(e.Graphics, e.Header.Text.ToUpperInvariant(), header,
                    new Rectangle(e.Bounds.X + PageStyle.S(10), e.Bounds.Y, e.Bounds.Width - PageStyle.S(20), e.Bounds.Height),
                    PageStyle.TextMuted, flags);
            };

            lv.DrawItem += delegate (object s, DrawListViewItemEventArgs e) { };

            lv.DrawSubItem += delegate (object s, DrawListViewSubItemEventArgs e)
            {
                Color back = e.Item.Selected ? PageStyle.OrangeTint : Color.White;
                using (var brush = new SolidBrush(back))
                {
                    e.Graphics.FillRectangle(brush, e.Bounds);
                }
                using (var pen = new Pen(PageStyle.Border))
                {
                    e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                }

                bool isStatus = e.ColumnIndex == statusColumn;
                Color fore = isStatus ? PageStyle.StatusColor(e.SubItem.Text) : PageStyle.TextPrimary;
                Font font = (e.ColumnIndex == 0 || isStatus) ? strong : regular;
                TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                flags |= e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
                Rectangle cell = e.Bounds;
                if (e.ColumnIndex == 0)
                {
                    cell.Width = e.Header.Width - cell.X; // column 0 can report the whole row width
                }
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, font,
                    new Rectangle(cell.X + PageStyle.S(10), cell.Y, cell.Width - PageStyle.S(20), cell.Height),
                    fore, flags);
            };
        }

        /// <summary>Makes one column take all the width the other columns leave free.</summary>
        public static void Stretch(ListView lv, int column)
        {
            bool busy = false;
            Action fit = delegate
            {
                if (busy)
                {
                    return;
                }
                busy = true;
                int others = 0;
                for (int i = 0; i < lv.Columns.Count; i++)
                {
                    if (i != column)
                    {
                        others += lv.Columns[i].Width;
                    }
                }
                lv.Columns[column].Width = Math.Max(PageStyle.S(110), lv.ClientSize.Width - others);
                busy = false;
            };
            lv.ClientSizeChanged += delegate { fit(); };
            fit();
        }
    }

    // ================================================================== dialogs

    /// <summary>Add a new member, or edit an existing one.</summary>
    internal sealed class MemberDialog : Form
    {
        private readonly MemberRecord _existing;
        private readonly TextBox _name, _phone, _email;
        private readonly ComboBox _plan;
        private readonly DateTimePicker _valid;
        private readonly Label _error;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal MemberRecord Result { get; private set; }

        public MemberDialog(MemberRecord existing)
        {
            _existing = existing;
            bool isNew = existing == null;

            AutoScaleMode = AutoScaleMode.None;
            Text = isNew ? "Add member" : "Edit member";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;

            int pad = PageStyle.S(28), w = PageStyle.S(400), y = pad;

            Label title = PageStyle.MakeLabel(isNew ? "ADD MEMBER" : "EDIT MEMBER", PageStyle.Display(28),
                PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            title.SetBounds(pad, y, w, PageStyle.S(44));
            Controls.Add(title);
            y = title.Bottom + PageStyle.S(8);

            _name = AddTextField("Full name", existing != null ? existing.Name : "", pad, ref y, w);
            _phone = AddTextField("Mobile number", existing != null ? existing.Phone : "", pad, ref y, w);
            _email = AddTextField("Email (optional)", existing != null ? existing.Email : "", pad, ref y, w);

            Controls.Add(Caption("Plan", pad, y, w));
            y += PageStyle.S(24);
            _plan = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = PageStyle.Body(15),
                Location = new Point(pad, y),
                Width = w
            };
            _plan.Items.AddRange(PageData.PlanNames);
            if (existing != null && !string.IsNullOrEmpty(existing.Plan) && !_plan.Items.Contains(existing.Plan))
            {
                _plan.Items.Add(existing.Plan); // a plan that is hidden now: do not change the member's plan by accident
            }
            _plan.SelectedItem = existing != null && _plan.Items.Contains(existing.Plan) ? existing.Plan : PageData.PlanNames[0];
            Controls.Add(_plan);
            y += _plan.Height + PageStyle.S(16);

            if (!isNew)
            {
                Controls.Add(Caption("Valid until (manual correction)", pad, y, w));
                y += PageStyle.S(24);
                _valid = new DateTimePicker
                {
                    Format = DateTimePickerFormat.Custom,
                    CustomFormat = "MMM d, yyyy",
                    Font = PageStyle.Body(15),
                    Location = new Point(pad, y),
                    Width = w,
                    Value = existing.ValidUntil
                };
                Controls.Add(_valid);
                y += _valid.Height + PageStyle.S(16);
            }
            else
            {
                Label note = PageStyle.MakeLabel("The member is added without an active plan. Next you can record the first payment, which starts the plan.",
                    PageStyle.Body(12), PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
                note.SetBounds(pad, y, w, PageStyle.S(40));
                Controls.Add(note);
                y = note.Bottom + PageStyle.S(8);
            }

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y = _error.Bottom + PageStyle.S(8);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton(isNew ? "Add member" : "Save changes", true);
            int bw = (w - PageStyle.S(12)) / 2;
            cancel.SetBounds(pad, y, bw, PageStyle.S(48));
            save.SetBounds(pad + bw + PageStyle.S(12), y, bw, PageStyle.S(48));
            save.Click += SaveClicked;
            Controls.Add(cancel);
            Controls.Add(save);
            y = save.Bottom + pad;

            AcceptButton = save;
            CancelButton = cancel;
            ClientSize = new Size(pad * 2 + w, y);
        }

        private Label Caption(string text, int x, int y, int w)
        {
            Label l = PageStyle.MakeLabel(text, PageStyle.BodyStrong(13), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.SetBounds(x, y, w, PageStyle.S(22));
            return l;
        }

        private TextBox AddTextField(string caption, string value, int x, ref int y, int w)
        {
            Controls.Add(Caption(caption, x, y, w));
            y += PageStyle.S(24);
            var box = new TextBox
            {
                Text = value ?? "",
                Font = PageStyle.Body(15),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(x, y),
                Width = w
            };
            Controls.Add(box);
            y += box.PreferredHeight + PageStyle.S(16);
            return box;
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            string name = _name.Text.Trim();
            string phone = _phone.Text.Trim();
            string email = _email.Text.Trim();

            if (name.Length == 0)
            {
                _error.Text = "Enter the member's full name.";
                _name.Focus();
                return;
            }
            if (PageData.Digits(phone).Length < 7)
            {
                _error.Text = "Enter a valid mobile number.";
                _phone.Focus();
                return;
            }
            if (email.Length > 0 && (!email.Contains("@") || !email.Contains(".")))
            {
                _error.Text = "That email address does not look right.";
                _email.Focus();
                return;
            }

            if (_existing == null)
            {
                var created = new MemberRecord
                {
                    Id = PageData.NextMemberId(),
                    Name = name,
                    Phone = phone,
                    Email = email,
                    Plan = (string)_plan.SelectedItem,
                    ValidUntil = DateTime.Today.AddDays(-1) // no active plan until the first payment is recorded
                };
                PageData.AddMember(created);
                Result = created;
            }
            else
            {
                _existing.Name = name;
                _existing.Phone = phone;
                _existing.Email = email;
                _existing.Plan = (string)_plan.SelectedItem;
                _existing.ValidUntil = _valid.Value.Date;
                PageData.UpdateMember(_existing);
                Result = _existing;
            }
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Record a payment that renews (or starts) a member's plan.</summary>
    internal sealed class RenewDialog : Form
    {
        private sealed class MemberChoice
        {
            public readonly MemberRecord Member;
            public MemberChoice(MemberRecord m) { Member = m; }
            public override string ToString() { return Member.Name + "  (" + Member.Id + ")"; }
        }

        private readonly MemberRecord _fixed;
        private readonly ComboBox _member, _plan, _method;
        private readonly Label _amount, _until, _note, _error;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal PaymentRecord Payment { get; private set; }

        private readonly bool _selfService;

        /// <param name="selfService">true when the member pays for themselves (member portal): friendlier wording.</param>
        /// <param name="preselectPlan">plan to select first (for example the one picked in a list); null = the member's own plan.</param>
        public RenewDialog(MemberRecord member, bool selfService = false, string preselectPlan = null)
        {
            _fixed = member;
            _selfService = selfService;

            AutoScaleMode = AutoScaleMode.None;
            Text = selfService ? "Renew my plan" : "Record payment";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;

            int pad = PageStyle.S(28), w = PageStyle.S(400), y = pad;

            Label title = PageStyle.MakeLabel(selfService ? "RENEW MY PLAN" : "RECORD PAYMENT", PageStyle.Display(28), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            title.SetBounds(pad, y, w, PageStyle.S(44));
            Controls.Add(title);
            y = title.Bottom + PageStyle.S(8);

            Controls.Add(Caption("Member", pad, y, w));
            y += PageStyle.S(24);
            if (member != null)
            {
                Label who = PageStyle.MakeLabel(member.Name + "  (" + member.Id + ")", PageStyle.BodyStrong(15),
                    PageStyle.TextPrimary, PageStyle.Subtle, ContentAlignment.MiddleLeft);
                who.Padding = new Padding(PageStyle.S(10), 0, 0, 0);
                who.SetBounds(pad, y, w, PageStyle.S(34));
                Controls.Add(who);
                y = who.Bottom + PageStyle.S(16);
            }
            else
            {
                _member = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(15), Location = new Point(pad, y), Width = w };
                foreach (MemberRecord m in PageData.Members.OrderBy(x => x.Name))
                {
                    _member.Items.Add(new MemberChoice(m));
                }
                Controls.Add(_member);
                y += _member.Height + PageStyle.S(16);
            }

            Controls.Add(Caption("Plan", pad, y, w));
            y += PageStyle.S(24);
            _plan = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(15), Location = new Point(pad, y), Width = w };
            _plan.Items.AddRange(PageData.PlanNames);
            Controls.Add(_plan);
            y += _plan.Height + PageStyle.S(16);

            Controls.Add(Caption("Payment method", pad, y, w));
            y += PageStyle.S(24);
            _method = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(15), Location = new Point(pad, y), Width = w };
            _method.Items.AddRange(PageData.PaymentMethods);
            _method.SelectedIndex = 0;
            Controls.Add(_method);
            y += _method.Height + PageStyle.S(20);

            // Summary box
            var summary = new Panel { BackColor = PageStyle.Subtle, Location = new Point(pad, y), Size = new Size(w, PageStyle.S(110)) };
            Label amountCaption = PageStyle.MakeLabel("Amount", PageStyle.Body(13), PageStyle.TextMuted, PageStyle.Subtle, ContentAlignment.MiddleLeft);
            amountCaption.SetBounds(PageStyle.S(16), PageStyle.S(10), PageStyle.S(120), PageStyle.S(28));
            _amount = PageStyle.MakeLabel("", PageStyle.BodyStrong(18), PageStyle.TextPrimary, PageStyle.Subtle, ContentAlignment.MiddleRight);
            _amount.SetBounds(PageStyle.S(136), PageStyle.S(10), w - PageStyle.S(152), PageStyle.S(28));
            Label untilCaption = PageStyle.MakeLabel("New valid until", PageStyle.Body(13), PageStyle.TextMuted, PageStyle.Subtle, ContentAlignment.MiddleLeft);
            untilCaption.SetBounds(PageStyle.S(16), PageStyle.S(40), PageStyle.S(120), PageStyle.S(28));
            _until = PageStyle.MakeLabel("", PageStyle.BodyStrong(15), PageStyle.TextPrimary, PageStyle.Subtle, ContentAlignment.MiddleRight);
            _until.SetBounds(PageStyle.S(136), PageStyle.S(40), w - PageStyle.S(152), PageStyle.S(28));
            _note = PageStyle.MakeLabel("", PageStyle.Body(12), PageStyle.TextMuted, PageStyle.Subtle, ContentAlignment.TopLeft);
            _note.SetBounds(PageStyle.S(16), PageStyle.S(72), w - PageStyle.S(32), PageStyle.S(34));
            summary.Controls.Add(amountCaption);
            summary.Controls.Add(_amount);
            summary.Controls.Add(untilCaption);
            summary.Controls.Add(_until);
            summary.Controls.Add(_note);
            Controls.Add(summary);
            y = summary.Bottom + PageStyle.S(8);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y = _error.Bottom + PageStyle.S(8);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton(selfService ? "Pay now" : "Record payment", true);
            int bw = (w - PageStyle.S(12)) / 2;
            cancel.SetBounds(pad, y, bw, PageStyle.S(48));
            save.SetBounds(pad + bw + PageStyle.S(12), y, bw, PageStyle.S(48));
            save.Click += SaveClicked;
            Controls.Add(cancel);
            Controls.Add(save);
            y = save.Bottom + pad;

            AcceptButton = save;
            CancelButton = cancel;
            ClientSize = new Size(pad * 2 + w, y);

            // Start from the member's current plan, then keep the summary up to date.
            if (_member != null)
            {
                _member.SelectedIndexChanged += delegate { PickMemberPlan(); UpdateSummary(); };
                if (_member.Items.Count > 0) { _member.SelectedIndex = 0; }
            }
            _plan.SelectedIndexChanged += delegate { UpdateSummary(); };
            PickMemberPlan();
            if (preselectPlan != null && _plan.Items.Contains(preselectPlan))
            {
                _plan.SelectedItem = preselectPlan;
            }
            UpdateSummary();
        }

        private Label Caption(string text, int x, int y, int w)
        {
            Label l = PageStyle.MakeLabel(text, PageStyle.BodyStrong(13), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.SetBounds(x, y, w, PageStyle.S(22));
            return l;
        }

        private MemberRecord CurrentMember()
        {
            if (_fixed != null)
            {
                return _fixed;
            }
            MemberChoice choice = _member.SelectedItem as MemberChoice;
            return choice != null ? choice.Member : null;
        }

        private void PickMemberPlan()
        {
            MemberRecord m = CurrentMember();
            string plan = m != null && PageData.PlanNames.Contains(m.Plan) ? m.Plan : PageData.PlanNames[0];
            _plan.SelectedItem = plan;
        }

        private void UpdateSummary()
        {
            MemberRecord m = CurrentMember();
            string plan = _plan.SelectedItem as string;
            if (m == null || plan == null)
            {
                _amount.Text = "";
                _until.Text = "";
                _note.Text = "";
                return;
            }
            _amount.Text = PageStyle.Money(PageData.PriceOf(plan));
            _until.Text = PageStyle.Date(PageData.RenewedUntil(m, plan));
            int months = PageData.MonthsOf(plan);
            string monthText = months == 1 ? "1 month" : months + " months";
            _note.Text = m.ValidUntil.Date >= DateTime.Today
                ? "Adds " + monthText + " after the current end date (" + PageStyle.Date(m.ValidUntil) + ")."
                : "The plan has lapsed, so " + monthText + " start today.";
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            MemberRecord m = CurrentMember();
            string plan = _plan.SelectedItem as string;
            string method = _method.SelectedItem as string;
            if (m == null)
            {
                _error.Text = "Choose a member.";
                return;
            }
            if (plan == null || method == null)
            {
                _error.Text = "Choose a plan and a payment method.";
                return;
            }

            Payment = PageData.Renew(m, plan, method);
            if (_selfService)
            {
                MessageBox.Show(this,
                    "Payment received. Thank you!" + Environment.NewLine + "Receipt " + Payment.Receipt + ": " + PageStyle.Money(Payment.Amount) + " by " + method + "." +
                    Environment.NewLine + "Your membership is now valid until " + PageStyle.Date(m.ValidUntil) + ".",
                    "Payment received", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(this,
                    "Payment " + Payment.Receipt + " recorded: " + PageStyle.Money(Payment.Amount) + " by " + method + "." +
                    Environment.NewLine + m.Name + " is now valid until " + PageStyle.Date(m.ValidUntil) + ".",
                    "Payment recorded", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            DialogResult = DialogResult.OK;
        }
    }

    // ================================================================== Members page

    internal sealed class MembersPage : UserControl
    {
        private readonly TextBox _search;
        private readonly ComboBox _filter;
        private readonly ListView _list;
        private readonly Label _count;

        private readonly CardPanel _detail;
        private readonly AvatarBox _avatar;
        private readonly Label _name, _idLine, _chip, _empty;
        private readonly Label[] _caps = new Label[5];
        private readonly Label[] _vals = new Label[5];
        private readonly Button _delete, _viewId, _edit, _renew;
        private MemberRecord _selected;

        public MembersPage()
        {
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            // ---- list card
            var listCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };

            _list = new ListView { Dock = DockStyle.Fill };
            _list.Columns.Add("Name", PageStyle.S(200));
            _list.Columns.Add("ID", PageStyle.S(110));
            _list.Columns.Add("Plan", PageStyle.S(150));
            _list.Columns.Add("Valid until", PageStyle.S(130));
            _list.Columns.Add("Status", PageStyle.S(130));
            ListStyler.Apply(_list, 4);
            ListStyler.Stretch(_list, 0);
            _list.SelectedIndexChanged += delegate
            {
                ShowMember(_list.SelectedItems.Count > 0 ? (MemberRecord)_list.SelectedItems[0].Tag : null);
            };

            _count = PageStyle.MakeLabel("", PageStyle.Body(12), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _count.Dock = DockStyle.Bottom;
            _count.Height = PageStyle.S(36);
            _count.Padding = new Padding(PageStyle.S(16), 0, 0, 0);

            var bar = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(88), BackColor = Color.White };
            Label searchCaption = PageStyle.MakeLabel("Search by name, ID, phone or email", PageStyle.BodyStrong(12),
                PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _search = new TextBox { Font = PageStyle.Body(15), BorderStyle = BorderStyle.FixedSingle };
            _filter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(15) };
            _filter.Items.AddRange(new object[] { "All statuses", "Active", "Expiring soon", "Expired" });
            _filter.SelectedIndex = 0;
            bar.Controls.Add(searchCaption);
            bar.Controls.Add(_search);
            bar.Controls.Add(_filter);
            Action layoutBar = delegate
            {
                int pad = PageStyle.S(16), gap = PageStyle.S(12);
                searchCaption.SetBounds(pad, PageStyle.S(10), bar.ClientSize.Width - pad * 2, PageStyle.S(22));
                _filter.Width = PageStyle.S(170);
                _filter.Location = new Point(bar.ClientSize.Width - pad - _filter.Width, PageStyle.S(38));
                _search.Location = new Point(pad, PageStyle.S(38));
                _search.Width = Math.Max(PageStyle.S(120), _filter.Left - gap - pad);
            };
            bar.Resize += delegate { layoutBar(); };
            layoutBar();
            _search.TextChanged += delegate { Refill(); };
            _filter.SelectedIndexChanged += delegate { Refill(); };

            listCard.Controls.Add(_list);   // Fill first,
            listCard.Controls.Add(_count);  // then Bottom,
            listCard.Controls.Add(bar);     // then Top

            // ---- detail card
            _detail = new CardPanel { Dock = DockStyle.Fill };
            _avatar = new AvatarBox();
            _name = PageStyle.MakeLabel("", PageStyle.Display(26), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _idLine = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _chip = PageStyle.MakeLabel("", PageStyle.BodyStrong(13), PageStyle.Green, PageStyle.GreenTint, ContentAlignment.MiddleCenter);
            _empty = PageStyle.MakeLabel("Select a member to see their profile, plan and renewal options.", PageStyle.Body(14),
                PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            string[] captions = { "Phone", "Email", "Plan", "Valid until", "Time left" };
            for (int i = 0; i < captions.Length; i++)
            {
                _caps[i] = PageStyle.MakeLabel(captions[i], PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                _vals[i] = PageStyle.MakeLabel("", PageStyle.BodyStrong(14), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleRight);
                _detail.Controls.Add(_caps[i]);
                _detail.Controls.Add(_vals[i]);
            }
            _edit = PageStyle.MakeButton("Edit member", false);
            _renew = PageStyle.MakeButton("Renew plan", true);
            _viewId = PageStyle.MakeButton("View ID card", false);
            _viewId.Click += delegate { ViewIdSelected(); };
            _delete = PageStyle.MakeButton("Delete member", false);
            _delete.ForeColor = PageStyle.Danger;
            _delete.FlatAppearance.BorderColor = PageStyle.Danger;
            _delete.Click += delegate { DeleteSelected(); };
            _edit.Click += delegate { EditSelected(); };
            _renew.Click += delegate { RenewSelected(); };
            _detail.Controls.Add(_avatar);
            _detail.Controls.Add(_name);
            _detail.Controls.Add(_idLine);
            _detail.Controls.Add(_chip);
            _detail.Controls.Add(_empty);
            _detail.Controls.Add(_delete);
            _detail.Controls.Add(_viewId);
            _detail.Controls.Add(_edit);
            _detail.Controls.Add(_renew);
            _detail.Resize += delegate { LayoutDetail(); };

            var detailHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(390), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(24), 0, 0, 0) };
            detailHost.Controls.Add(_detail);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(listCard);   // Fill first,
            content.Controls.Add(detailHost); // then Right

            // ---- header
            var header = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(84), BackColor = PageStyle.Page };
            Label title = PageStyle.MakeLabel("MEMBERS", PageStyle.Display(36), PageStyle.TextPrimary, PageStyle.Page, ContentAlignment.MiddleLeft);
            title.Dock = DockStyle.Top;
            title.Height = PageStyle.S(52);
            Label sub = PageStyle.MakeLabel("Search, add and update member accounts and plans", PageStyle.Body(14), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.MiddleLeft);
            sub.Dock = DockStyle.Fill;
            Button add = PageStyle.MakeButton("+  Add member", true);
            add.Dock = DockStyle.Fill;
            add.Click += delegate { AddMember(); };
            var addHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(190), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(16), PageStyle.S(16), 0, PageStyle.S(16)) };
            addHost.Controls.Add(add);
            header.Controls.Add(sub);
            header.Controls.Add(title);
            header.Controls.Add(addHost);

            Controls.Add(content); // Fill first, then Top
            Controls.Add(header);

            PageData.Changed += OnDataChanged;
            Refill();
            ShowMember(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                PageData.Changed -= OnDataChanged;
            }
            base.Dispose(disposing);
        }

        private void OnDataChanged(object sender, EventArgs e)
        {
            Refill();
        }

        private void Refill()
        {
            string keepId = _selected != null ? _selected.Id : null;
            string q = _search.Text.Trim().ToLowerInvariant();
            string qDigits = PageData.Digits(q);
            int filter = _filter.SelectedIndex;
            int shown = 0;

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (MemberRecord m in PageData.Members.OrderBy(x => x.Name))
            {
                MemberStatus status = PageData.StatusOf(m);
                if (filter == 1 && status != MemberStatus.Active) { continue; }
                if (filter == 2 && status != MemberStatus.ExpiringSoon) { continue; }
                if (filter == 3 && status != MemberStatus.Expired) { continue; }
                if (q.Length > 0)
                {
                    bool hit = m.Name.ToLowerInvariant().Contains(q) ||
                               m.Id.ToLowerInvariant().Contains(q) ||
                               (m.Email ?? "").ToLowerInvariant().Contains(q) ||
                               (qDigits.Length > 0 && PageData.Digits(m.Phone).Contains(qDigits));
                    if (!hit) { continue; }
                }

                var item = new ListViewItem(m.Name) { Tag = m };
                item.SubItems.Add(m.Id);
                item.SubItems.Add(m.Plan);
                item.SubItems.Add(PageStyle.Date(m.ValidUntil));
                item.SubItems.Add(PageData.StatusText(status));
                _list.Items.Add(item);
                if (m.Id == keepId)
                {
                    item.Selected = true;
                }
                shown++;
            }
            _list.EndUpdate();

            _count.Text = shown + " of " + PageData.Members.Count + " members";
            if (_list.SelectedItems.Count == 0)
            {
                ShowMember(null);
            }
        }

        private void SelectMember(string id)
        {
            foreach (ListViewItem item in _list.Items)
            {
                if (((MemberRecord)item.Tag).Id == id)
                {
                    item.Selected = true;
                    item.EnsureVisible();
                    return;
                }
            }
        }

        private void ShowMember(MemberRecord m)
        {
            _selected = m;
            bool has = m != null;
            _avatar.Visible = has;
            _name.Visible = has;
            _idLine.Visible = has;
            _chip.Visible = has;
            _empty.Visible = !has;
            _delete.Enabled = has;
            _viewId.Enabled = has;
            _edit.Enabled = has;
            _renew.Enabled = has;
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].Visible = has;
                _vals[i].Visible = has;
            }
            if (!has)
            {
                return;
            }

            string[] words = m.Name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            _avatar.Initials = words.Length == 0 ? "?" : (words.Length == 1 ? words[0].Substring(0, 1) : words[0].Substring(0, 1) + words[1].Substring(0, 1)).ToUpperInvariant();
            _name.Text = m.Name;
            _idLine.Text = m.Id;

            string status = PageData.StatusText(PageData.StatusOf(m));
            _chip.Text = status;
            _chip.ForeColor = PageStyle.StatusColor(status);
            _chip.BackColor = PageStyle.StatusTint(status);

            int days = PageData.DaysLeft(m);
            _vals[0].Text = m.Phone;
            _vals[1].Text = string.IsNullOrEmpty(m.Email) ? "-" : m.Email;
            _vals[2].Text = m.Plan;
            _vals[3].Text = PageStyle.Date(m.ValidUntil);
            _vals[4].Text = days > 1 ? days + " days" : days == 1 ? "1 day" : days == 0 ? "Ends today" : "Expired " + (-days) + (days == -1 ? " day ago" : " days ago");
            LayoutDetail();
        }

        private void LayoutDetail()
        {
            int pad = PageStyle.S(24);
            int w = _detail.ClientSize.Width - pad * 2;
            if (w <= 0)
            {
                return;
            }
            int y = pad;
            _empty.SetBounds(pad, pad, w, PageStyle.S(60));
            _avatar.SetBounds(pad, y, PageStyle.S(64), PageStyle.S(64));
            _name.SetBounds(pad + PageStyle.S(80), y + PageStyle.S(2), w - PageStyle.S(80), PageStyle.S(36));
            _idLine.SetBounds(pad + PageStyle.S(80), y + PageStyle.S(38), w - PageStyle.S(80), PageStyle.S(24));
            y += PageStyle.S(64) + PageStyle.S(18);
            _chip.SetBounds(pad, y, PageStyle.S(140), PageStyle.S(30));
            y += PageStyle.S(30) + PageStyle.S(20);
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].SetBounds(pad, y, PageStyle.S(100), PageStyle.S(28));
                _vals[i].SetBounds(pad + PageStyle.S(100), y, w - PageStyle.S(100), PageStyle.S(28));
                y += PageStyle.S(40);
            }
            _renew.SetBounds(pad, _detail.ClientSize.Height - pad - PageStyle.S(48), w, PageStyle.S(48));
            _edit.SetBounds(pad, _renew.Top - PageStyle.S(10) - PageStyle.S(44), w, PageStyle.S(44));
            _viewId.SetBounds(pad, _edit.Top - PageStyle.S(10) - PageStyle.S(44), w, PageStyle.S(44));
            _delete.SetBounds(pad, _viewId.Top - PageStyle.S(22) - PageStyle.S(44), w, PageStyle.S(44));
        }

        private void AddMember()
        {
            using (var dialog = new MemberDialog(null))
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                {
                    return;
                }
                SelectMember(dialog.Result.Id);
                using (var pay = new RenewDialog(dialog.Result))
                {
                    pay.ShowDialog(FindForm()); // first payment starts the plan; Cancel leaves the member without an active plan
                }
            }
        }

        private void EditSelected()
        {
            if (_selected == null) { return; }
            using (var dialog = new MemberDialog(_selected))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        private void DeleteSelected()
        {
            if (_selected == null) { return; }
            MemberRecord m = _selected;

            string reason;
            if (!PageData.CanDeleteMember(m, out reason))
            {
                MessageBox.Show(FindForm(), reason, "Delete member", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string paid = PageData.StatusOf(m) == MemberStatus.Expired
                ? ""
                : "\n\nTheir plan is still active until " + PageStyle.Date(m.ValidUntil) + ". The days they paid for will be lost.";
            DialogResult answer = MessageBox.Show(FindForm(),
                "Delete the account of " + m.Name + " (" + m.Id + ")?\n\n" +
                "They will no longer be able to sign in or check in. Their payments and workout history are kept for the records." +
                paid + "\n\nThis cannot be undone.",
                "Delete member", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) { return; }

            PageData.DeleteMember(m);
        }

        private void ViewIdSelected()
        {
            if (_selected == null) { return; }
            using (var dialog = FitDeskCentral.Portal.IdCardDialog.ForMember(_selected))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        private void RenewSelected()
        {
            if (_selected == null) { return; }
            using (var dialog = new RenewDialog(_selected))
            {
                dialog.ShowDialog(FindForm());
            }
        }
    }

    // ================================================================== Billing page

    internal sealed class BillingPage : UserControl
    {
        private readonly Label _todayValue, _monthValue, _soonValue, _expiredValue;
        private readonly ListView _tx, _due;
        private readonly Label _copied;
        private readonly Button _renewDue, _copy;

        public BillingPage()
        {
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            // ---- transactions card
            var txCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _tx = new ListView { Dock = DockStyle.Fill };
            _tx.Columns.Add("Date", PageStyle.S(130));
            _tx.Columns.Add("Receipt", PageStyle.S(86));
            _tx.Columns.Add("Member", PageStyle.S(180));
            _tx.Columns.Add("Plan", PageStyle.S(130));
            _tx.Columns.Add("Amount", PageStyle.S(110), HorizontalAlignment.Right);
            _tx.Columns.Add("Method", PageStyle.S(150));
            _tx.Columns.Add("Status", PageStyle.S(80));
            ListStyler.Apply(_tx, 6);
            ListStyler.Stretch(_tx, 2);
            txCard.Controls.Add(_tx);
            txCard.Controls.Add(PageParts.CardTitle("TRANSACTIONS")); // Fill first, then Top

            // ---- renewals due card
            var dueCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _due = new ListView { Dock = DockStyle.Fill };
            _due.Columns.Add("Member", PageStyle.S(180));
            _due.Columns.Add("Valid until", PageStyle.S(120));
            _due.Columns.Add("Status", PageStyle.S(120));
            ListStyler.Apply(_due, 2);
            ListStyler.Stretch(_due, 0);
            _due.SelectedIndexChanged += delegate
            {
                bool has = _due.SelectedItems.Count > 0;
                _renewDue.Enabled = has;
                _copy.Enabled = has;
                _copied.Text = "";
            };

            var dueBar = new Panel { Dock = DockStyle.Bottom, Height = PageStyle.S(104), BackColor = Color.White };
            _renewDue = PageStyle.MakeButton("Record renewal", true);
            _copy = PageStyle.MakeButton("Copy reminder", false);
            _copied = PageStyle.MakeLabel("", PageStyle.Body(12), PageStyle.Green, Color.White, ContentAlignment.MiddleLeft);
            _renewDue.Enabled = false;
            _copy.Enabled = false;
            _renewDue.Click += delegate { RenewSelectedDue(); };
            _copy.Click += delegate { CopyReminder(); };
            dueBar.Controls.Add(_renewDue);
            dueBar.Controls.Add(_copy);
            dueBar.Controls.Add(_copied);
            dueBar.Resize += delegate
            {
                int pad = PageStyle.S(16), gap = PageStyle.S(12);
                int bw = (dueBar.ClientSize.Width - pad * 2 - gap) / 2;
                _renewDue.SetBounds(pad, PageStyle.S(16), bw, PageStyle.S(44));
                _copy.SetBounds(pad + bw + gap, PageStyle.S(16), bw, PageStyle.S(44));
                _copied.SetBounds(pad, PageStyle.S(66), dueBar.ClientSize.Width - pad * 2, PageStyle.S(26));
            };

            dueCard.Controls.Add(_due);                          // Fill first,
            dueCard.Controls.Add(dueBar);                        // then Bottom,
            dueCard.Controls.Add(PageParts.CardTitle("RENEWALS DUE"));     // then Top

            var dueHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(410), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(24), 0, 0, 0) };
            dueHost.Controls.Add(dueCard);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(txCard);   // Fill first,
            content.Controls.Add(dueHost);  // then Right

            // ---- summary cards
            var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = PageStyle.S(104), BackColor = PageStyle.Page, ColumnCount = 4, RowCount = 1 };
            for (int i = 0; i < 4; i++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            }
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _todayValue = PageParts.AddStat(stats, 0, 4, "COLLECTED TODAY", PageStyle.TextPrimary, 32);
            _monthValue = PageParts.AddStat(stats, 1, 4, "COLLECTED THIS MONTH", PageStyle.TextPrimary, 32);
            _soonValue = PageParts.AddStat(stats, 2, 4, "EXPIRING IN 7 DAYS", PageStyle.Amber, 32);
            _expiredValue = PageParts.AddStat(stats, 3, 4, "EXPIRED", PageStyle.Danger, 32);

            // ---- header
            var header = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(84), BackColor = PageStyle.Page };
            Label title = PageStyle.MakeLabel("BILLING", PageStyle.Display(36), PageStyle.TextPrimary, PageStyle.Page, ContentAlignment.MiddleLeft);
            title.Dock = DockStyle.Top;
            title.Height = PageStyle.S(52);
            Label sub = PageStyle.MakeLabel("Payments, renewals and reminders for expiring plans", PageStyle.Body(14), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.MiddleLeft);
            sub.Dock = DockStyle.Fill;
            Button record = PageStyle.MakeButton("+  Record payment", true);
            record.Dock = DockStyle.Fill;
            record.Click += delegate
            {
                using (var dialog = new RenewDialog(null))
                {
                    dialog.ShowDialog(FindForm());
                }
            };
            var recordHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(210), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(16), PageStyle.S(16), 0, PageStyle.S(16)) };
            recordHost.Controls.Add(record);
            header.Controls.Add(sub);
            header.Controls.Add(title);
            header.Controls.Add(recordHost);

            Controls.Add(content); // Fill first, then the Top panels (the last added sits highest)
            Controls.Add(stats);
            Controls.Add(header);

            PageData.Changed += OnDataChanged;
            Refill();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                PageData.Changed -= OnDataChanged;
            }
            base.Dispose(disposing);
        }

        private void OnDataChanged(object sender, EventArgs e)
        {
            Refill();
        }

        private void Refill()
        {
            DateTime today = DateTime.Today;
            _todayValue.Text = PageStyle.Money(PageData.CollectedOn(today));
            _monthValue.Text = PageStyle.Money(PageData.CollectedInMonthOf(today));

            // transactions, newest first
            _tx.BeginUpdate();
            _tx.Items.Clear();
            foreach (PaymentRecord p in PageData.Payments.OrderByDescending(x => x.When))
            {
                var item = new ListViewItem(PageStyle.DateTimeText(p.When)) { Tag = p };
                item.SubItems.Add(p.Receipt);
                item.SubItems.Add(p.MemberName);
                item.SubItems.Add(p.Plan);
                item.SubItems.Add(PageStyle.Money(p.Amount));
                item.SubItems.Add(p.Method);
                item.SubItems.Add(p.Status);
                _tx.Items.Add(item);
            }
            _tx.EndUpdate();

            // renewals due: expiring within 7 days or already expired, soonest first
            string keepId = _due.SelectedItems.Count > 0 ? ((MemberRecord)_due.SelectedItems[0].Tag).Id : null;
            int soon = 0, expired = 0;
            _due.BeginUpdate();
            _due.Items.Clear();
            foreach (MemberRecord m in PageData.Members.OrderBy(x => x.ValidUntil))
            {
                MemberStatus status = PageData.StatusOf(m);
                if (status == MemberStatus.Active) { continue; }
                if (status == MemberStatus.ExpiringSoon) { soon++; } else { expired++; }

                var item = new ListViewItem(m.Name) { Tag = m };
                item.SubItems.Add(PageStyle.Date(m.ValidUntil));
                item.SubItems.Add(PageData.StatusText(status));
                _due.Items.Add(item);
                if (m.Id == keepId)
                {
                    item.Selected = true;
                }
            }
            _due.EndUpdate();
            _soonValue.Text = soon.ToString(CultureInfo.InvariantCulture);
            _expiredValue.Text = expired.ToString(CultureInfo.InvariantCulture);

            bool has = _due.SelectedItems.Count > 0;
            _renewDue.Enabled = has;
            _copy.Enabled = has;
        }

        private MemberRecord SelectedDue()
        {
            return _due.SelectedItems.Count > 0 ? (MemberRecord)_due.SelectedItems[0].Tag : null;
        }

        private void RenewSelectedDue()
        {
            MemberRecord m = SelectedDue();
            if (m == null) { return; }
            using (var dialog = new RenewDialog(m))
            {
                dialog.ShowDialog(FindForm());
            }
        }

        private void CopyReminder()
        {
            MemberRecord m = SelectedDue();
            if (m == null) { return; }

            string first = m.Name.Split(' ')[0];
            string when = PageData.DaysLeft(m) < 0
                ? "expired on " + PageStyle.Date(m.ValidUntil)
                : "expires on " + PageStyle.Date(m.ValidUntil);
            string message = "Hi " + first + ", this is FitDesk Central. Your " + m.Plan + " membership " + when +
                             ". Renew at the front desk to keep your gym access. Thank you!";
            try
            {
                Clipboard.SetText(message);
                _copied.Text = "Reminder copied. Paste it into SMS, Messenger or email.";
            }
            catch (Exception)
            {
                _copied.Text = "Could not reach the clipboard. Try again.";
            }
        }
    }

    // ================================================================== Plans page

    /// <summary>Add a new plan, or edit the price, benefits and availability of an existing one.</summary>
    internal sealed class PlanDialog : Form
    {
        private readonly PlanRecord _existing;
        private readonly ComboBox _tier, _period;
        private readonly Label _nameLabel, _error;
        private readonly NumericUpDown _price;
        private readonly TextBox _benefits;
        private readonly CheckBox _active;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal PlanRecord Result { get; private set; }

        public PlanDialog(PlanRecord existing)
        {
            _existing = existing;
            bool isNew = existing == null;

            AutoScaleMode = AutoScaleMode.None;
            Text = isNew ? "New plan" : "Edit plan";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;

            int pad = PageStyle.S(28), w = PageStyle.S(400), y = pad;

            Label title = PageStyle.MakeLabel(isNew ? "NEW PLAN" : "EDIT PLAN", PageStyle.Display(28),
                PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            title.SetBounds(pad, y, w, PageStyle.S(44));
            Controls.Add(title);
            y = title.Bottom + PageStyle.S(8);

            if (isNew)
            {
                Controls.Add(Caption("Tier", pad, y, w));
                y += PageStyle.S(24);
                _tier = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Font = PageStyle.Body(15), Location = new Point(pad, y), Width = w };
                var tiers = new List<string> { "Silver", "Gold", "Platinum" };
                foreach (PlanRecord p in PageData.Plans)
                {
                    if (!tiers.Contains(p.Tier)) { tiers.Add(p.Tier); }
                }
                _tier.Items.AddRange(tiers.ToArray());
                _tier.SelectedIndex = 0;
                Controls.Add(_tier);
                y += _tier.Height + PageStyle.S(16);

                Controls.Add(Caption("Billing period", pad, y, w));
                y += PageStyle.S(24);
                _period = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(15), Location = new Point(pad, y), Width = w };
                _period.Items.AddRange(new object[] { "Monthly", "Quarterly", "Annual" });
                _period.SelectedIndex = 0;
                Controls.Add(_period);
                y += _period.Height + PageStyle.S(8);

                _nameLabel = PageStyle.MakeLabel("", PageStyle.BodyStrong(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                _nameLabel.SetBounds(pad, y, w, PageStyle.S(26));
                Controls.Add(_nameLabel);
                y = _nameLabel.Bottom + PageStyle.S(8);

                _tier.TextChanged += delegate { UpdateName(); };
                _period.SelectedIndexChanged += delegate { UpdateName(); };
            }
            else
            {
                Label name = PageStyle.MakeLabel(existing.Name, PageStyle.BodyStrong(16), PageStyle.TextPrimary, PageStyle.Subtle, ContentAlignment.MiddleLeft);
                name.Padding = new Padding(PageStyle.S(10), 0, 0, 0);
                name.SetBounds(pad, y, w, PageStyle.S(36));
                Controls.Add(name);
                y = name.Bottom + PageStyle.S(16);
            }

            Controls.Add(Caption("Price for the whole period (pesos)", pad, y, w));
            y += PageStyle.S(24);
            _price = new NumericUpDown
            {
                DecimalPlaces = 2,
                Minimum = 0m,
                Maximum = 1000000m,
                Increment = 100m,
                ThousandsSeparator = true,
                Font = PageStyle.Body(15),
                Location = new Point(pad, y),
                Width = w,
                Value = isNew ? 1000m : existing.Price
            };
            Controls.Add(_price);
            y += _price.Height + PageStyle.S(16);

            Controls.Add(Caption("What it includes (one benefit per line)", pad, y, w));
            y += PageStyle.S(24);
            _benefits = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                Font = PageStyle.Body(14),
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(pad, y),
                Size = new Size(w, PageStyle.S(120)),
                Text = isNew ? "" : (existing.Benefits ?? "").Replace("\n", Environment.NewLine)
            };
            Controls.Add(_benefits);
            y += _benefits.Height + PageStyle.S(12);

            _active = new CheckBox
            {
                Text = "Offer this plan to members",
                AutoSize = true,
                Font = PageStyle.Body(14),
                ForeColor = PageStyle.TextPrimary,
                BackColor = Color.White,
                Location = new Point(pad, y),
                Checked = isNew || existing.Active,
                Cursor = Cursors.Hand
            };
            Controls.Add(_active);
            y += PageStyle.S(34);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y = _error.Bottom + PageStyle.S(8);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton(isNew ? "Add plan" : "Save changes", true);
            int bw = (w - PageStyle.S(12)) / 2;
            cancel.SetBounds(pad, y, bw, PageStyle.S(48));
            save.SetBounds(pad + bw + PageStyle.S(12), y, bw, PageStyle.S(48));
            save.Click += SaveClicked;
            Controls.Add(cancel);
            Controls.Add(save);
            y = save.Bottom + pad;

            AcceptButton = null; // Enter must add a new line in the benefits box, so it does not press Save
            CancelButton = cancel;
            ClientSize = new Size(pad * 2 + w, y);
            UpdateName();
        }

        private Label Caption(string text, int x, int y, int w)
        {
            Label l = PageStyle.MakeLabel(text, PageStyle.BodyStrong(13), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.SetBounds(x, y, w, PageStyle.S(22));
            return l;
        }

        private string NewName()
        {
            return _tier.Text.Trim() + " " + (string)_period.SelectedItem;
        }

        private void UpdateName()
        {
            if (_nameLabel != null && _tier != null && _period != null)
            {
                _nameLabel.Text = "Plan name:  " + NewName();
            }
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            if (_price.Value <= 0m)
            {
                _error.Text = "Enter a price greater than zero.";
                _price.Focus();
                return;
            }

            string[] lines = _benefits.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            string benefits = string.Join("\n", lines);

            if (_existing == null)
            {
                string tier = _tier.Text.Trim();
                if (tier.Length == 0)
                {
                    _error.Text = "Enter a tier name, for example Silver or Gold.";
                    _tier.Focus();
                    return;
                }
                string name = NewName();
                if (PageData.FindPlan(name) != null)
                {
                    _error.Text = "A plan called " + name + " already exists.";
                    return;
                }
                string period = (string)_period.SelectedItem;
                var created = new PlanRecord
                {
                    Name = name,
                    Tier = tier,
                    Months = period == "Annual" ? 12 : period == "Quarterly" ? 3 : 1,
                    Price = _price.Value,
                    Benefits = benefits,
                    Active = _active.Checked
                };
                PageData.AddPlan(created);
                Result = created;
            }
            else
            {
                if (!_active.Checked && _existing.Active && PageData.Plans.Count(p => p.Active) <= 1)
                {
                    _error.Text = "At least one plan must stay on sale.";
                    return;
                }
                _existing.Price = _price.Value;
                _existing.Benefits = benefits;
                _existing.Active = _active.Checked;
                PageData.UpdatePlan(_existing);
                Result = _existing;
            }
            DialogResult = DialogResult.OK;
        }
    }

    internal sealed class PlansPage : UserControl
    {
        private readonly ListView _list;
        private readonly Label _activeMembers, _plansOffered, _popular, _recurring;

        private readonly CardPanel _detail;
        private readonly Label _name, _chip, _price, _priceCaption, _includes, _benefits, _empty;
        private readonly Label[] _caps = new Label[3];
        private readonly Label[] _vals = new Label[3];
        private readonly Button _edit;
        private PlanRecord _selected;

        public PlansPage()
        {
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            // ---- plan list
            var listCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _list = new ListView { Dock = DockStyle.Fill };
            _list.Columns.Add("Plan", PageStyle.S(200));
            _list.Columns.Add("Period", PageStyle.S(110));
            _list.Columns.Add("Price", PageStyle.S(130), HorizontalAlignment.Right);
            _list.Columns.Add("Per month", PageStyle.S(130), HorizontalAlignment.Right);
            _list.Columns.Add("Members", PageStyle.S(100), HorizontalAlignment.Right);
            _list.Columns.Add("Status", PageStyle.S(100));
            ListStyler.Apply(_list, 5);
            ListStyler.Stretch(_list, 0);
            _list.SelectedIndexChanged += delegate
            {
                ShowPlan(_list.SelectedItems.Count > 0 ? (PlanRecord)_list.SelectedItems[0].Tag : null);
            };
            listCard.Controls.Add(_list);                           // Fill first, then Top
            listCard.Controls.Add(PageParts.CardTitle("MEMBERSHIP PLANS"));

            // ---- detail card
            _detail = new CardPanel { Dock = DockStyle.Fill };
            _name = PageStyle.MakeLabel("", PageStyle.Display(28), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _chip = PageStyle.MakeLabel("", PageStyle.BodyStrong(13), PageStyle.Green, PageStyle.GreenTint, ContentAlignment.MiddleCenter);
            _price = PageStyle.MakeLabel("", PageStyle.Display(40), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _priceCaption = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _includes = PageStyle.MakeLabel("WHAT IT INCLUDES", PageStyle.BodyStrong(12), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _benefits = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextPrimary, Color.White, ContentAlignment.TopLeft);
            _benefits.AutoEllipsis = false;
            _empty = PageStyle.MakeLabel("Select a plan to see its price, what it includes and how many members are on it.", PageStyle.Body(14),
                PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            string[] captions = { "Per month", "Active members", "Expiring in 7 days" };
            for (int i = 0; i < captions.Length; i++)
            {
                _caps[i] = PageStyle.MakeLabel(captions[i], PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                _vals[i] = PageStyle.MakeLabel("", PageStyle.BodyStrong(14), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleRight);
                _detail.Controls.Add(_caps[i]);
                _detail.Controls.Add(_vals[i]);
            }
            _edit = PageStyle.MakeButton("Edit plan", true);
            _edit.Click += delegate { EditSelected(); };
            _detail.Controls.Add(_name);
            _detail.Controls.Add(_chip);
            _detail.Controls.Add(_price);
            _detail.Controls.Add(_priceCaption);
            _detail.Controls.Add(_includes);
            _detail.Controls.Add(_benefits);
            _detail.Controls.Add(_empty);
            _detail.Controls.Add(_edit);
            _detail.Resize += delegate { LayoutDetail(); };

            var detailHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(390), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(24), 0, 0, 0) };
            detailHost.Controls.Add(_detail);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(listCard);   // Fill first,
            content.Controls.Add(detailHost); // then Right

            // ---- summary cards
            var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = PageStyle.S(104), BackColor = PageStyle.Page, ColumnCount = 4, RowCount = 1 };
            for (int i = 0; i < 4; i++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            }
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _activeMembers = PageParts.AddStat(stats, 0, 4, "ACTIVE MEMBERS", PageStyle.TextPrimary, 32);
            _plansOffered = PageParts.AddStat(stats, 1, 4, "PLANS ON SALE", PageStyle.TextPrimary, 32);
            _popular = PageParts.AddStat(stats, 2, 4, "MOST POPULAR PLAN", PageStyle.Orange, 24);
            _recurring = PageParts.AddStat(stats, 3, 4, "MONTHLY RECURRING", PageStyle.Green, 32);

            // ---- header
            Button add = PageStyle.MakeButton("+  New plan", true);
            add.Click += delegate { AddPlan(); };
            Panel header = PageParts.MakeHeader("PLANS", "Membership tiers, prices and what each plan includes", add, PageStyle.S(190));

            Controls.Add(content); // Fill first, then the Top panels (the last added sits highest)
            Controls.Add(stats);
            Controls.Add(header);

            PageData.Changed += OnDataChanged;
            Refill();
            ShowPlan(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                PageData.Changed -= OnDataChanged;
            }
            base.Dispose(disposing);
        }

        private void OnDataChanged(object sender, EventArgs e)
        {
            Refill();
        }

        private void Refill()
        {
            string keep = _selected != null ? _selected.Name : null;

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (PlanRecord p in PageData.Plans)
            {
                var item = new ListViewItem(p.Name) { Tag = p };
                item.SubItems.Add(PageData.PeriodName(p.Months));
                item.SubItems.Add(PageStyle.Money(p.Price));
                item.SubItems.Add(PageStyle.Money(p.Price / Math.Max(1, p.Months)));
                item.SubItems.Add(PageData.ActiveMembersOn(p.Name).ToString(CultureInfo.InvariantCulture));
                item.SubItems.Add(p.Active ? "Active" : "Hidden");
                _list.Items.Add(item);
                if (p.Name == keep)
                {
                    item.Selected = true;
                }
            }
            _list.EndUpdate();

            int active = PageData.Members.Count(m => PageData.StatusOf(m) != MemberStatus.Expired);
            _activeMembers.Text = active.ToString(CultureInfo.InvariantCulture);
            _plansOffered.Text = PageData.Plans.Count(p => p.Active).ToString(CultureInfo.InvariantCulture);
            _recurring.Text = PageStyle.Money(PageData.MonthlyRecurringRevenue());

            PlanRecord top = PageData.Plans.OrderByDescending(p => PageData.ActiveMembersOn(p.Name)).FirstOrDefault();
            _popular.Text = top != null && PageData.ActiveMembersOn(top.Name) > 0 ? top.Name : "-";

            if (_list.SelectedItems.Count == 0)
            {
                ShowPlan(null);
            }
        }

        private void ShowPlan(PlanRecord p)
        {
            _selected = p;
            bool has = p != null;
            _name.Visible = has;
            _chip.Visible = has;
            _price.Visible = has;
            _priceCaption.Visible = has;
            _includes.Visible = has;
            _benefits.Visible = has;
            _empty.Visible = !has;
            _edit.Enabled = has;
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].Visible = has;
                _vals[i].Visible = has;
            }
            if (!has)
            {
                return;
            }

            _name.Text = p.Name;
            string status = p.Active ? "Active" : "Hidden";
            _chip.Text = p.Active ? "On sale" : "Hidden";
            _chip.ForeColor = PageStyle.StatusColor(status);
            _chip.BackColor = PageStyle.StatusTint(status);
            _price.Text = PageStyle.Money(p.Price);
            _priceCaption.Text = p.Months == 1 ? "per month" : p.Months == 12 ? "per year" : "every " + p.Months + " months";
            _vals[0].Text = PageStyle.Money(p.Price / Math.Max(1, p.Months));
            _vals[1].Text = PageData.ActiveMembersOn(p.Name).ToString(CultureInfo.InvariantCulture);
            _vals[2].Text = PageData.ExpiringMembersOn(p.Name).ToString(CultureInfo.InvariantCulture);

            string[] lines = (p.Benefits ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            _benefits.Text = lines.Length == 0 ? "No benefits listed yet." : string.Join(Environment.NewLine, lines.Select(l => "\u2022  " + l.Trim()));
            LayoutDetail();
        }

        private void LayoutDetail()
        {
            int pad = PageStyle.S(24);
            int w = _detail.ClientSize.Width - pad * 2;
            if (w <= 0)
            {
                return;
            }
            _empty.SetBounds(pad, pad, w, PageStyle.S(60));

            int y = pad;
            _name.SetBounds(pad, y, w, PageStyle.S(40));
            y += PageStyle.S(40) + PageStyle.S(8);
            _chip.SetBounds(pad, y, PageStyle.S(110), PageStyle.S(28));
            y += PageStyle.S(28) + PageStyle.S(14);
            _price.SetBounds(pad, y, w, PageStyle.S(56));
            y += PageStyle.S(56);
            _priceCaption.SetBounds(pad, y, w, PageStyle.S(24));
            y += PageStyle.S(24) + PageStyle.S(18);

            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].SetBounds(pad, y, PageStyle.S(150), PageStyle.S(28));
                _vals[i].SetBounds(pad + PageStyle.S(150), y, w - PageStyle.S(150), PageStyle.S(28));
                y += PageStyle.S(36);
            }
            y += PageStyle.S(10);
            _includes.SetBounds(pad, y, w, PageStyle.S(24));
            y += PageStyle.S(28);

            _edit.SetBounds(pad, _detail.ClientSize.Height - pad - PageStyle.S(48), w, PageStyle.S(48));
            _benefits.SetBounds(pad, y, w, Math.Max(PageStyle.S(40), _edit.Top - PageStyle.S(12) - y));
        }

        private void AddPlan()
        {
            using (var dialog = new PlanDialog(null))
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                {
                    return;
                }
                foreach (ListViewItem item in _list.Items)
                {
                    if (((PlanRecord)item.Tag).Name == dialog.Result.Name)
                    {
                        item.Selected = true;
                        item.EnsureVisible();
                        break;
                    }
                }
            }
        }

        private void EditSelected()
        {
            if (_selected == null) { return; }
            using (var dialog = new PlanDialog(_selected))
            {
                dialog.ShowDialog(FindForm());
            }
        }
    }

    // ================================================================== show a page next to your sidebar

    /// <summary>
    /// Shows a page on the right-hand side of a form, beside its sidebar, and removes it again.
    /// It finds the sidebar by itself (the tall, narrow panel at the left edge), so your own layout is not touched.
    ///     PageHost.Show(this, new FitDeskCentral.Pages.MembersPage());   // sidebar "Members"
    ///     PageHost.Show(this, new FitDeskCentral.Pages.BillingPage());   // sidebar "Billing"
    ///     PageHost.Close(this);                                          // sidebar "Check-in": back to your screen
    /// </summary>
    internal static class PageHost
    {
        private const string HostName = "FitDeskPageHost";

        public static void Show(Form form, Control page)
        {
            Close(form);
            int left = FindSidebarRight(form);
            page.Name = HostName;
            page.Dock = DockStyle.None;
            page.SetBounds(left, 0, Math.Max(0, form.ClientSize.Width - left), form.ClientSize.Height);
            page.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            form.Controls.Add(page);
            page.BringToFront();
        }

        public static void Close(Form form)
        {
            foreach (Control c in form.Controls.Cast<Control>().Where(x => x.Name == HostName).ToList())
            {
                form.Controls.Remove(c);
                c.Dispose(); // the page stops listening for data changes
            }
        }

        private static int FindSidebarRight(Form form)
        {
            int best = 0;
            Size client = form.ClientSize;
            foreach (Control c in AllControls(form))
            {
                if (!c.Visible || c.Width <= 0 || c.Name == HostName)
                {
                    continue;
                }
                Rectangle r = form.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
                bool atLeftEdge = r.Left <= 2 && r.Top <= 2;
                bool tall = r.Height >= client.Height * 0.8;
                bool narrow = r.Width >= PageStyle.S(120) && r.Width <= client.Width * 0.4;
                if (atLeftEdge && tall && narrow && r.Right > best)
                {
                    best = r.Right;
                }
            }
            return best > 0 ? best : PageStyle.S(236); // fallback if no sidebar was found
        }

        private static IEnumerable<Control> AllControls(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control grandChild in AllControls(child))
                {
                    yield return grandChild;
                }
            }
        }
    }

    // ================================================================== preview window

    /// <summary>Opens the two pages on their own, so you can try them before wiring them into your sidebar.</summary>
    internal sealed class PagesPreviewForm : Form
    {
        private readonly Panel _host;

        public PagesPreviewForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "FitDesk Central - Members and Billing preview";
            BackColor = PageStyle.Page;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(PageStyle.S(1000), PageStyle.S(640));
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(PageStyle.S(1440), area.Width - 40), Math.Min(PageStyle.S(900), area.Height - 80));

            _host = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page };

            var bar = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(64), BackColor = PageStyle.Ink900, Padding = new Padding(PageStyle.S(24), PageStyle.S(10), 0, PageStyle.S(10)) };
            Button plans = NavButton("Plans");
            Button billing = NavButton("Billing");
            Button members = NavButton("Members");
            members.Click += delegate { ShowPage(new MembersPage()); };
            billing.Click += delegate { ShowPage(new BillingPage()); };
            plans.Click += delegate { ShowPage(new PlansPage()); };
            bar.Controls.Add(plans);    // Left-docked controls: the last added sits leftmost
            bar.Controls.Add(new Panel { Dock = DockStyle.Left, Width = PageStyle.S(12), BackColor = PageStyle.Ink900 });
            bar.Controls.Add(billing);
            bar.Controls.Add(new Panel { Dock = DockStyle.Left, Width = PageStyle.S(12), BackColor = PageStyle.Ink900 });
            bar.Controls.Add(members);

            Controls.Add(_host);
            Controls.Add(bar);
            ShowPage(new MembersPage());
        }

        private static Button NavButton(string text)
        {
            Button b = PageStyle.MakeButton(text, true);
            b.Dock = DockStyle.Left;
            b.Width = PageStyle.S(140);
            return b;
        }

        private void ShowPage(Control page)
        {
            List<Control> old = _host.Controls.Cast<Control>().ToList();
            _host.Controls.Clear();
            foreach (Control c in old)
            {
                c.Dispose(); // lets the old page stop listening for data changes
            }
            page.Dock = DockStyle.Fill;
            _host.Controls.Add(page);
        }
    }
}