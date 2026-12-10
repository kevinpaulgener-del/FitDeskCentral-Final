// FitDesk Central - Member side (single file): digital membership card, my plan, payments, account.
//
// Needs: Models.cs (Member, MockData), MembersBillingPages.cs (shared look, plans and payments) and the
// training files (TrainingData.cs, TrainingUI.cs, MemberTraining.cs) for the member's Training section.
// Everything is built in code (no designer, no .resx) and lives in the namespace FitDeskCentral.Portal.
//
// Hook it into your login (after the password check succeeded for the Member role), one line:
//     FitDeskCentral.Portal.MemberPortal.Open(this, userTextBox.Text);
// It hides the login window, shows the member's portal, and shows the login again after "Sign out".
//
// To try it by itself, run (for example from Program.Main):
//     Application.Run(new FitDeskCentral.Portal.MemberPortalForm(MockData.Find("FD-004218")));

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using FitDeskCentral.Pages;
using FitDeskCentral.Training;

namespace FitDeskCentral.Portal
{
    // ================================================================== data link and login hook

    /// <summary>
    /// Keeps the member portal and the rest of the system on the same data: it loads the members from MockData
    /// into the page data, and writes every renewal or contact change back to the Member objects.
    /// </summary>
    internal sealed class DataBridge : IDisposable
    {
        private readonly List<Member> _members;

        public DataBridge(List<Member> members)
        {
            _members = members;
            PageData.LoadMembers(_members.Select(m => new MemberRecord
            {
                Id = m.Id,
                Name = m.Name,
                Phone = m.Phone,
                Plan = m.Plan,
                Email = "",
                ValidUntil = m.ValidUntil
            }).ToList());
            PageData.Changed += OnChanged;
        }

        private void OnChanged(object sender, EventArgs e)
        {
            foreach (MemberRecord rec in PageData.Members)
            {
                Member m = _members.FirstOrDefault(x => x.Id == rec.Id);
                if (m == null)
                {
                    _members.Add(new Member { Id = rec.Id, Name = rec.Name, Phone = rec.Phone, Plan = rec.Plan, ValidUntil = rec.ValidUntil });
                    continue;
                }
                m.Name = rec.Name;
                m.Phone = rec.Phone;
                m.Plan = rec.Plan;
                m.ValidUntil = rec.ValidUntil;
            }
        }

        public void Dispose()
        {
            PageData.Changed -= OnChanged;
        }
    }

    internal static class MemberPortal
    {
        /// <summary>Finds the member behind a login name: a member ID, or an email address.</summary>
        public static Member FindMember(string idOrEmail)
        {
            string key = (idOrEmail ?? "").Trim();
            if (key.Length == 0)
            {
                return null;
            }

            Member byId = MockData.Members.FirstOrDefault(m => string.Equals(m.Id, key, StringComparison.OrdinalIgnoreCase));
            if (byId != null)
            {
                return byId;
            }

            // the demo login also accepts Carlo's email, and any email saved on a member's account
            if (string.Equals(key, "carlo.mendoza@example.com", StringComparison.OrdinalIgnoreCase))
            {
                return MockData.Members.FirstOrDefault(m => m.Id == "FD-004218");
            }
            MemberRecord byEmail = PageData.Members.FirstOrDefault(r => !string.IsNullOrEmpty(r.Email) &&
                string.Equals(r.Email, key, StringComparison.OrdinalIgnoreCase));
            return byEmail != null ? MockData.Members.FirstOrDefault(m => m.Id == byEmail.Id) : null;
        }

        /// <summary>
        /// Call this after the login succeeded for the Member role. Hides the login window, shows the portal,
        /// then shows the login again after "Sign out" (or closes the login, and so the app, when the portal is closed).
        /// </summary>
        public static void Open(Form login, string idOrEmail)
        {
            Member member = FindMember(idOrEmail);
            if (member == null)
            {
                MessageBox.Show(login, "No member account was found for \"" + idOrEmail + "\".", "FitDesk Central",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool signedOut;
            login.Hide();
            using (var portal = new MemberPortalForm(member))
            {
                portal.ShowDialog();
                signedOut = portal.SignedOut;
            }
            if (signedOut)
            {
                login.Show();
            }
            else
            {
                login.Close();
            }
        }
    }

    // ================================================================== the digital card

    internal sealed class CardInfo
    {
        public string Name;
        public string Id;
        public string Tier;
        public string Period;
        public MemberStatus Status;
        public string ValidUntil;

        public static CardInfo From(MemberRecord rec)
        {
            PlanRecord plan = PageData.FindPlan(rec.Plan);
            string firstWord = (rec.Plan ?? "").Split(' ')[0];
            return new CardInfo
            {
                Name = rec.Name,
                Id = rec.Id,
                Tier = plan != null ? plan.Tier : firstWord,
                Period = PageData.PeriodName(PageData.MonthsOf(rec.Plan)),
                Status = PageData.StatusOf(rec),
                ValidUntil = PageStyle.Date(rec.ValidUntil)
            };
        }
    }

    /// <summary>
    /// Code 39 barcode. Front desk scanners read it like a keyboard typing the member ID, so the
    /// Check-in box (which accepts a typed ID and Enter) works with it as it is.
    /// </summary>
    internal static class Code39
    {
        private const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%*";

        // one pattern per character of Alphabet: 9 elements, bar / space alternating, N = narrow, W = wide
        private static readonly string[] Patterns =
        {
            "NNNWWNWNN", "WNNWNNNNW", "NNWWNNNNW", "WNWWNNNNN", "NNNWWNNNW", "WNNWWNNNN", "NNWWWNNNN", "NNNWNNWNW", "WNNWNNWNN", "NNWWNNWNN", // 0-9
            "WNNNNWNNW", "NNWNNWNNW", "WNWNNWNNN", "NNNNWWNNW", "WNNNWWNNN", "NNWNWWNNN", "NNNNNWWNW", "WNNNNWWNN", "NNWNNWWNN", "NNNNWWWNN", // A-J
            "WNNNNNNWW", "NNWNNNNWW", "WNWNNNNWN", "NNNNWNNWW", "WNNNWNNWN", "NNWNWNNWN", "NNNNNNWWW", "WNNNNNWWN", "NNWNNNWWN", "NNNNWNWWN", // K-T
            "WWNNNNNNW", "NWWNNNNNW", "WWWNNNNNN", "NWNNWNNNW", "WWNNWNNNN", "NWWNWNNNN",                                                   // U-Z
            "NWNNNNWNW", "WWNNNNWNN", "NWWNNNWNN",                                                                                       // - . space
            "NWNWNWNNN", "NWNWNNNWN", "NWNNNWNWN", "NNNWNWNWN",                                                                           // $ / + %
            "NWNNWNWNN"                                                                                                                  // * (start / stop)
        };

        public static bool CanEncode(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            foreach (char c in text.ToUpperInvariant())
            {
                if (c == '*' || Alphabet.IndexOf(c) < 0)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Width in narrow bars of the whole barcode, including a quiet zone of 10 on each side.</summary>
        public static int Units(string text)
        {
            int chars = text.Length + 2; // start and stop characters
            return 20 + chars * 15 + (chars - 1);
        }

        /// <summary>Draws the barcode centered in <paramref name="area"/> on a solid background.</summary>
        public static void Draw(Graphics g, string text, Rectangle area, Color bars, Color back)
        {
            using (var backBrush = new SolidBrush(back))
            {
                g.FillRectangle(backBrush, area);
            }
            if (!CanEncode(text))
            {
                return;
            }

            string data = "*" + text.ToUpperInvariant() + "*";
            int total = Units(text);
            int unit = Math.Max(1, area.Width / total); // whole pixels per narrow bar keeps the bars sharp
            int x = area.X + (area.Width - total * unit) / 2 + 10 * unit;

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var barBrush = new SolidBrush(bars))
            {
                foreach (char c in data)
                {
                    string pattern = Patterns[Alphabet.IndexOf(c)];
                    for (int i = 0; i < 9; i++)
                    {
                        int w = (pattern[i] == 'W' ? 3 : 1) * unit;
                        if (i % 2 == 0)
                        {
                            g.FillRectangle(barBrush, x, area.Y, w, area.Height);
                        }
                        x += w;
                    }
                    x += unit; // narrow gap between characters
                }
            }
            g.SmoothingMode = old;
        }
    }

    internal static class CardRenderer
    {
        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color StatusFill(MemberStatus s)
        {
            return s == MemberStatus.Active ? PageStyle.Green : s == MemberStatus.ExpiringSoon ? PageStyle.Amber : PageStyle.Danger;
        }

        private static string StatusWord(MemberStatus s)
        {
            return s == MemberStatus.Active ? "ACTIVE" : s == MemberStatus.ExpiringSoon ? "EXPIRING SOON" : "EXPIRED";
        }

        /// <summary>Draws the whole card (w x h pixels) with its top-left corner at 0,0.</summary>
        public static void Render(Graphics g, int w, int h, CardInfo c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, w - 1, h - 1);
            TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;

            using (GraphicsPath card = RoundRect(rect, PageStyle.S(22)))
            {
                using (var gradient = new LinearGradientBrush(rect, PageStyle.Ink900, PageStyle.Ink700, 45f))
                {
                    g.FillPath(gradient, card);
                }

                // soft light circle for depth, clipped to the card shape
                GraphicsState state = g.Save();
                g.SetClip(card, CombineMode.Intersect);
                using (var glow = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                {
                    g.FillEllipse(glow, (int)(w * 0.52), -(int)(w * 0.42), (int)(w * 0.8), (int)(w * 0.8));
                }
                g.Restore(state);
            }

            int pad = PageStyle.S(28);

            // brand
            using (Font brand = PageStyle.Display(20))
            {
                TextRenderer.DrawText(g, "FITDESK CENTRAL", brand, new Rectangle(pad, PageStyle.S(22), w / 2, PageStyle.S(34)), Color.White, flags);
            }

            // tier badge, top right
            string badge = ((c.Tier ?? "") + "  \u00B7  " + (c.Period ?? "")).ToUpperInvariant();
            using (Font badgeFont = PageStyle.Display(17))
            {
                Size ts = TextRenderer.MeasureText(g, badge, badgeFont, new Size(w, 100), TextFormatFlags.NoPadding);
                int bw = ts.Width + PageStyle.S(32), bh = PageStyle.S(36);
                var br = new Rectangle(w - pad - bw, PageStyle.S(20), bw, bh);
                using (GraphicsPath pill = RoundRect(br, bh / 2))
                using (var fill = new SolidBrush(PageStyle.OrangeBright))
                {
                    g.FillPath(fill, pill);
                }
                TextRenderer.DrawText(g, badge, badgeFont, br, PageStyle.Ink900, flags | TextFormatFlags.HorizontalCenter);
            }

            // name and ID
            using (Font nameFont = PageStyle.Display(36))
            {
                TextRenderer.DrawText(g, (c.Name ?? "").ToUpperInvariant(), nameFont, new Rectangle(pad, PageStyle.S(80), w - pad * 2, PageStyle.S(58)), Color.White, flags);
            }
            Color muted = ColorTranslator.FromHtml("#B4B8C4");
            using (Font idFont = PageStyle.BodyStrong(17))
            {
                TextRenderer.DrawText(g, "MEMBER ID   " + c.Id, idFont, new Rectangle(pad, PageStyle.S(138), w - pad * 2, PageStyle.S(26)), muted, flags);
            }

            // status chip and valid-until date
            string word = StatusWord(c.Status);
            using (Font chipFont = PageStyle.BodyStrong(13))
            using (Font dateFont = PageStyle.BodyStrong(14))
            {
                Size cs = TextRenderer.MeasureText(g, word, chipFont, new Size(w, 100), TextFormatFlags.NoPadding);
                var chip = new Rectangle(pad, PageStyle.S(174), cs.Width + PageStyle.S(28), PageStyle.S(30));
                using (GraphicsPath pill = RoundRect(chip, chip.Height / 2))
                using (var fill = new SolidBrush(StatusFill(c.Status)))
                {
                    g.FillPath(fill, pill);
                }
                TextRenderer.DrawText(g, word, chipFont, chip, Color.White, flags | TextFormatFlags.HorizontalCenter);
                string until = (c.Status == MemberStatus.Expired ? "Expired " : "Valid until ") + c.ValidUntil;
                TextRenderer.DrawText(g, until, dateFont, new Rectangle(chip.Right + PageStyle.S(14), chip.Y, w - chip.Right - pad - PageStyle.S(14), chip.Height), muted, flags);
            }

            // barcode on a white strip
            var strip = new Rectangle(PageStyle.S(18), h - PageStyle.S(110), w - PageStyle.S(36) - 1, PageStyle.S(92));
            using (GraphicsPath stripPath = RoundRect(strip, PageStyle.S(12)))
            using (var white = new SolidBrush(Color.White))
            {
                g.FillPath(white, stripPath);
            }
            Code39.Draw(g, c.Id ?? "", new Rectangle(strip.X + PageStyle.S(12), strip.Y + PageStyle.S(10), strip.Width - PageStyle.S(24), PageStyle.S(52)), Color.Black, Color.White);
            using (Font small = PageStyle.Body(12))
            {
                TextRenderer.DrawText(g, c.Id ?? "", small, new Rectangle(strip.X, strip.Y + PageStyle.S(64), strip.Width, PageStyle.S(22)), PageStyle.Ink900, flags | TextFormatFlags.HorizontalCenter);
            }
        }
    }

    /// <summary>The member's digital card as a control.</summary>
    internal sealed class DigitalCard : Control
    {
        private CardInfo _info = new CardInfo();

        public DigitalCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PageStyle.Page;
            Size = new Size(PageStyle.S(560), PageStyle.S(340));
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal CardInfo Info
        {
            get { return _info; }
            set { _info = value ?? new CardInfo(); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            CardRenderer.Render(e.Graphics, Width, Height, _info);
        }
    }

    // ================================================================== dialogs

    /// <summary>The member edits their own mobile number and email.</summary>
    internal sealed class ContactDialog : Form
    {
        private readonly MemberRecord _rec;
        private readonly TextBox _phone, _email;
        private readonly Label _error;

        public ContactDialog(MemberRecord rec)
        {
            _rec = rec;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Contact details";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;

            int pad = PageStyle.S(28), w = PageStyle.S(400), y = pad;

            Label title = PageStyle.MakeLabel("CONTACT DETAILS", PageStyle.Display(28), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            title.SetBounds(pad, y, w, PageStyle.S(44));
            Controls.Add(title);
            y = title.Bottom + PageStyle.S(8);

            _phone = AddField("Mobile number", rec.Phone, pad, ref y, w);
            _email = AddField("Email (optional)", rec.Email, pad, ref y, w);

            Label note = PageStyle.MakeLabel("To change your name or your plan, ask the front desk or renew on the My Plan page.",
                PageStyle.Body(12), PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            note.SetBounds(pad, y, w, PageStyle.S(36));
            Controls.Add(note);
            y = note.Bottom + PageStyle.S(4);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.SetBounds(pad, y, w, PageStyle.S(24));
            Controls.Add(_error);
            y = _error.Bottom + PageStyle.S(8);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton("Save", true);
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

        private TextBox AddField(string caption, string value, int x, ref int y, int w)
        {
            Label l = PageStyle.MakeLabel(caption, PageStyle.BodyStrong(13), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.SetBounds(x, y, w, PageStyle.S(22));
            Controls.Add(l);
            y += PageStyle.S(24);
            var box = new TextBox { Text = value ?? "", Font = PageStyle.Body(15), BorderStyle = BorderStyle.FixedSingle, Location = new Point(x, y), Width = w };
            Controls.Add(box);
            y += box.PreferredHeight + PageStyle.S(16);
            return box;
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            string phone = _phone.Text.Trim();
            string email = _email.Text.Trim();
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
            _rec.Phone = phone;
            _rec.Email = email;
            PageData.UpdateMember(_rec);
            DialogResult = DialogResult.OK;
        }
    }

    // ================================================================== pages

    /// <summary>"My Card": the digital membership card and how to use it.</summary>
    internal sealed class MyCardPage : UserControl
    {
        private readonly Func<MemberRecord> _get;
        private readonly Action<int> _go;
        private readonly Panel _content;
        private readonly IdCardPair _card;
        private readonly Label _status;
        private readonly Button _action;
        private readonly Button _copy;
        private readonly CardPanel _steps;
        private readonly Label[] _stepText = new Label[3];
        private readonly AvatarBox[] _stepNo = new AvatarBox[3];

        public MyCardPage(Func<MemberRecord> getRecord, Action<int> navigate)
        {
            _get = getRecord;
            _go = navigate;
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            _content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, AutoScroll = true };
            _card = new IdCardPair();
            _status = PageStyle.MakeLabel("", PageStyle.BodyStrong(15), PageStyle.TextPrimary, PageStyle.Page, ContentAlignment.TopLeft);
            _status.AutoEllipsis = false;
            _action = PageStyle.MakeButton("View my plan", true);
            _action.Click += delegate { _go(1); };
            _copy = IdCardCopy.MakeButton();
            _copy.Click += delegate { IdCardCopy.Copy(_card, _copy); };
            _card.CodeClicked += delegate { IdCardCopy.Copy(_card, _copy); };

            _steps = new CardPanel { Padding = new Padding(1) };
            _steps.Controls.Add(PageParts.CardTitle("HOW CHECK-IN WORKS"));
            for (int i = 0; i < 3; i++)
            {
                var no = new AvatarBox { Size = new Size(PageStyle.S(36), PageStyle.S(36)), Font = PageStyle.Display(16), Initials = (i + 1).ToString(CultureInfo.InvariantCulture) };
                var text = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextPrimary, Color.White, ContentAlignment.TopLeft);
                text.AutoEllipsis = false;
                _stepNo[i] = no;
                _stepText[i] = text;
                _steps.Controls.Add(no);
                _steps.Controls.Add(text);
            }
            _steps.Resize += delegate { LayoutSteps(); };

            _content.Controls.Add(_card);
            _content.Controls.Add(_status);
            _content.Controls.Add(_action);
            _content.Controls.Add(_copy);
            _content.Controls.Add(_steps);
            _content.Resize += delegate { LayoutContent(); };

            Controls.Add(_content); // Fill first, then the header on top
            Controls.Add(PageParts.MakeHeader("MY MEMBER ID", "Your digital ID replaces the plastic one. Show it at the front desk. The code on the back resets your password.", null, 0));

            PageData.Changed += OnDataChanged;
            Refresh2();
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
            Refresh2();
        }

        private void LayoutContent()
        {
            int top = PageStyle.S(24);
            _card.Location = new Point(0, top);
            int sx = _card.Right + PageStyle.S(24);
            int sw = _content.ClientSize.Width - sx;
            _steps.Visible = sw >= PageStyle.S(300);
            _steps.SetBounds(sx, top, Math.Max(0, sw), _card.Height);
            _status.SetBounds(0, _card.Bottom + PageStyle.S(20), Math.Max(PageStyle.S(300), _content.ClientSize.Width), PageStyle.S(52));
            _action.SetBounds(0, _status.Bottom + PageStyle.S(8), PageStyle.S(220), PageStyle.S(48));
            _copy.SetBounds(_action.Right + PageStyle.S(12), _action.Top, PageStyle.S(260), PageStyle.S(48));
        }

        private void LayoutSteps()
        {
            int y = PageStyle.S(72);
            for (int i = 0; i < 3; i++)
            {
                _stepNo[i].Location = new Point(PageStyle.S(20), y);
                _stepText[i].SetBounds(PageStyle.S(68), y - PageStyle.S(2), Math.Max(PageStyle.S(60), _steps.ClientSize.Width - PageStyle.S(88)), PageStyle.S(70));
                y += PageStyle.S(84);
            }
        }

        private void Refresh2()
        {
            MemberRecord rec = _get();
            if (rec == null)
            {
                return;
            }
            _card.Info = IdCardInfo.ForMember(rec);

            MemberStatus st = PageData.StatusOf(rec);
            int days = PageData.DaysLeft(rec);
            string date = PageStyle.Date(rec.ValidUntil);
            if (st == MemberStatus.Active)
            {
                _status.Text = "Your plan is active until " + date + " (" + days + " days left).";
                _status.ForeColor = PageStyle.Green;
            }
            else if (st == MemberStatus.ExpiringSoon)
            {
                _status.Text = "Your plan ends on " + date + (days == 0 ? " (today)." : " (" + days + (days == 1 ? " day" : " days") + " left). Renew now to keep your access.");
                _status.ForeColor = PageStyle.Amber;
            }
            else
            {
                _status.Text = "Your plan expired on " + date + ". Renew to open the gate again.";
                _status.ForeColor = PageStyle.Danger;
            }
            _action.Text = st == MemberStatus.Active ? "View my plan" : "Renew my plan";

            _stepText[0].Text = "Open this page on your phone, or ask the front desk to pull up your account.";
            _stepText[1].Text = "The front desk scans the barcode, or types your member ID: " + rec.Id + ".";
            _stepText[2].Text = "Green means the gate opens. Red means renew your plan first.";
            LayoutContent();
            LayoutSteps();
        }
    }

    /// <summary>"My Plan": current plan, what it includes, and renewing or switching plans.</summary>
    internal sealed class MyPlanPage : UserControl
    {
        private readonly Func<MemberRecord> _get;
        private readonly ListView _list;
        private readonly Button _pay;
        private readonly CardPanel _current;
        private readonly Label _name, _chip, _price, _priceCaption, _includes, _benefits;
        private readonly Label[] _caps = new Label[3];
        private readonly Label[] _vals = new Label[3];

        public MyPlanPage(Func<MemberRecord> getRecord)
        {
            _get = getRecord;
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            // ---- current plan card
            _current = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _current.Controls.Add(PageParts.CardTitle("CURRENT PLAN"));
            _name = PageStyle.MakeLabel("", PageStyle.Display(30), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _chip = PageStyle.MakeLabel("", PageStyle.BodyStrong(13), PageStyle.Green, PageStyle.GreenTint, ContentAlignment.MiddleCenter);
            _price = PageStyle.MakeLabel("", PageStyle.Display(34), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _priceCaption = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _includes = PageStyle.MakeLabel("WHAT'S INCLUDED", PageStyle.BodyStrong(12), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _benefits = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextPrimary, Color.White, ContentAlignment.TopLeft);
            _benefits.AutoEllipsis = false;
            string[] captions = { "Valid until", "Time left", "Per month" };
            for (int i = 0; i < captions.Length; i++)
            {
                _caps[i] = PageStyle.MakeLabel(captions[i], PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                _vals[i] = PageStyle.MakeLabel("", PageStyle.BodyStrong(14), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleRight);
                _current.Controls.Add(_caps[i]);
                _current.Controls.Add(_vals[i]);
            }
            _current.Controls.Add(_name);
            _current.Controls.Add(_chip);
            _current.Controls.Add(_price);
            _current.Controls.Add(_priceCaption);
            _current.Controls.Add(_includes);
            _current.Controls.Add(_benefits);
            _current.Resize += delegate { LayoutCurrent(); };

            var currentHost = new Panel { Dock = DockStyle.Left, Width = PageStyle.S(400), BackColor = PageStyle.Page, Padding = new Padding(0, 0, PageStyle.S(24), 0) };
            currentHost.Controls.Add(_current);

            // ---- plans to choose from
            var choose = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _list = new ListView { Dock = DockStyle.Fill };
            _list.Columns.Add("Plan", PageStyle.S(200));
            _list.Columns.Add("Price", PageStyle.S(120), HorizontalAlignment.Right);
            _list.Columns.Add("Per month", PageStyle.S(120), HorizontalAlignment.Right);
            _list.Columns.Add("You save", PageStyle.S(100), HorizontalAlignment.Right);
            ListStyler.Apply(_list, -1);
            ListStyler.Stretch(_list, 0);
            _list.SelectedIndexChanged += delegate { _pay.Enabled = _list.SelectedItems.Count > 0; };

            var bar = new Panel { Dock = DockStyle.Bottom, Height = PageStyle.S(84), BackColor = Color.White, Padding = new Padding(PageStyle.S(16)) };
            _pay = PageStyle.MakeButton("Pay for the selected plan", true);
            _pay.Dock = DockStyle.Fill;
            _pay.Enabled = false;
            _pay.Click += delegate { PaySelected(); };
            bar.Controls.Add(_pay);

            choose.Controls.Add(_list);                          // Fill first, then Bottom, then Top
            choose.Controls.Add(bar);
            choose.Controls.Add(PageParts.CardTitle("RENEW OR SWITCH PLAN"));

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(choose);       // Fill first,
            content.Controls.Add(currentHost);  // then Left

            Button renew = PageStyle.MakeButton("Renew now", true);
            renew.Click += delegate { Pay(null); };

            Controls.Add(content);
            Controls.Add(PageParts.MakeHeader("MY PLAN", "Your current membership, and the plans you can renew or switch to", renew, PageStyle.S(170)));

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

        /// <summary>How much cheaper a longer plan is than paying the same tier month by month.</summary>
        internal static string Saves(PlanRecord p)
        {
            PlanRecord monthly = PageData.Plans.FirstOrDefault(x => x.Tier == p.Tier && x.Months == 1);
            if (p.Months <= 1 || monthly == null || monthly.Price <= 0m)
            {
                return "-";
            }
            decimal pct = 1m - p.Price / (monthly.Price * p.Months);
            return pct > 0m ? Math.Round(pct * 100m, 0).ToString(CultureInfo.InvariantCulture) + "%" : "-";
        }

        private void Refill()
        {
            MemberRecord rec = _get();
            if (rec == null)
            {
                return;
            }

            // ---- current plan
            PlanRecord plan = PageData.FindPlan(rec.Plan);
            MemberStatus st = PageData.StatusOf(rec);
            string status = PageData.StatusText(st);
            int months = PageData.MonthsOf(rec.Plan);
            decimal price = PageData.PriceOf(rec.Plan);
            _name.Text = rec.Plan;
            _chip.Text = status;
            _chip.ForeColor = PageStyle.StatusColor(status);
            _chip.BackColor = PageStyle.StatusTint(status);
            _price.Text = PageStyle.Money(price);
            _priceCaption.Text = months == 1 ? "per month" : months >= 12 ? "per year" : "every " + months + " months";
            int days = PageData.DaysLeft(rec);
            _vals[0].Text = PageStyle.Date(rec.ValidUntil);
            _vals[1].Text = days > 1 ? days + " days" : days == 1 ? "1 day" : days == 0 ? "Ends today" : "Expired";
            _vals[2].Text = PageStyle.Money(price / Math.Max(1, months));
            string[] lines = plan != null ? (plan.Benefits ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries) : new string[0];
            _benefits.Text = lines.Length == 0 ? "Ask the front desk what this plan includes." : string.Join(Environment.NewLine, lines.Select(l => "\u2022  " + l.Trim()));
            LayoutCurrent();

            // ---- plans on sale
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (PlanRecord p in PageData.Plans.Where(x => x.Active))
            {
                var item = new ListViewItem(p.Name == rec.Plan ? p.Name + "  (current)" : p.Name) { Tag = p };
                item.SubItems.Add(PageStyle.Money(p.Price));
                item.SubItems.Add(PageStyle.Money(p.Price / Math.Max(1, p.Months)));
                item.SubItems.Add(Saves(p));
                _list.Items.Add(item);
                if (p.Name == rec.Plan)
                {
                    item.Selected = true;
                }
            }
            _list.EndUpdate();
            _pay.Enabled = _list.SelectedItems.Count > 0;
        }

        private void LayoutCurrent()
        {
            int pad = PageStyle.S(24);
            int w = _current.ClientSize.Width - pad * 2;
            if (w <= 0)
            {
                return;
            }
            int y = PageStyle.S(70);
            _name.SetBounds(pad, y, w, PageStyle.S(44));
            y += PageStyle.S(44) + PageStyle.S(6);
            _chip.SetBounds(pad, y, PageStyle.S(130), PageStyle.S(28));
            y += PageStyle.S(28) + PageStyle.S(14);
            _price.SetBounds(pad, y, w, PageStyle.S(52));
            y += PageStyle.S(52);
            _priceCaption.SetBounds(pad, y, w, PageStyle.S(24));
            y += PageStyle.S(24) + PageStyle.S(18);
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].SetBounds(pad, y, PageStyle.S(120), PageStyle.S(28));
                _vals[i].SetBounds(pad + PageStyle.S(120), y, w - PageStyle.S(120), PageStyle.S(28));
                y += PageStyle.S(36);
            }
            y += PageStyle.S(10);
            _includes.SetBounds(pad, y, w, PageStyle.S(24));
            y += PageStyle.S(28);
            _benefits.SetBounds(pad, y, w, Math.Max(PageStyle.S(40), _current.ClientSize.Height - y - pad));
        }

        private void PaySelected()
        {
            if (_list.SelectedItems.Count == 0) { return; }
            Pay(((PlanRecord)_list.SelectedItems[0].Tag).Name);
        }

        private void Pay(string plan)
        {
            MemberRecord rec = _get();
            if (rec == null) { return; }
            using (var dialog = new RenewDialog(rec, true, plan))
            {
                dialog.ShowDialog(FindForm());
            }
        }
    }

    /// <summary>"Payments": the member's own payment history and receipts.</summary>
    internal sealed class MyPaymentsPage : UserControl
    {
        private readonly Func<MemberRecord> _get;
        private readonly ListView _list;
        private readonly Label _total, _last, _next;

        public MyPaymentsPage(Func<MemberRecord> getRecord)
        {
            _get = getRecord;
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _list = new ListView { Dock = DockStyle.Fill };
            _list.Columns.Add("Date", PageStyle.S(150));
            _list.Columns.Add("Receipt", PageStyle.S(100));
            _list.Columns.Add("Plan", PageStyle.S(200));
            _list.Columns.Add("Amount", PageStyle.S(130), HorizontalAlignment.Right);
            _list.Columns.Add("Method", PageStyle.S(170));
            _list.Columns.Add("Status", PageStyle.S(100));
            ListStyler.Apply(_list, 5);
            ListStyler.Stretch(_list, 2);
            card.Controls.Add(_list);
            card.Controls.Add(PageParts.CardTitle("PAYMENT HISTORY"));

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(card);

            var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = PageStyle.S(104), BackColor = PageStyle.Page, ColumnCount = 3, RowCount = 1 };
            for (int i = 0; i < 3; i++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
            }
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            _total = PageParts.AddStat(stats, 0, 3, "TOTAL PAID", PageStyle.TextPrimary, 30);
            _last = PageParts.AddStat(stats, 1, 3, "LAST PAYMENT", PageStyle.TextPrimary, 26);
            _next = PageParts.AddStat(stats, 2, 3, "PLAN VALID UNTIL", PageStyle.Orange, 26);

            Button pay = PageStyle.MakeButton("Pay now", true);
            pay.Click += delegate
            {
                MemberRecord rec = _get();
                if (rec == null) { return; }
                using (var dialog = new RenewDialog(rec, true, null))
                {
                    dialog.ShowDialog(FindForm());
                }
            };

            Controls.Add(content);
            Controls.Add(stats);
            Controls.Add(PageParts.MakeHeader("PAYMENTS", "Your payment history and receipts", pay, PageStyle.S(170)));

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
            MemberRecord rec = _get();
            if (rec == null)
            {
                return;
            }
            List<PaymentRecord> mine = PageData.Payments.Where(p => p.MemberId == rec.Id).OrderByDescending(p => p.When).ToList();

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (PaymentRecord p in mine)
            {
                var item = new ListViewItem(PageStyle.DateTimeText(p.When)) { Tag = p };
                item.SubItems.Add(p.Receipt);
                item.SubItems.Add(p.Plan);
                item.SubItems.Add(PageStyle.Money(p.Amount));
                item.SubItems.Add(p.Method);
                item.SubItems.Add(p.Status);
                _list.Items.Add(item);
            }
            _list.EndUpdate();

            _total.Text = PageStyle.Money(mine.Where(p => p.Status == "Paid").Sum(p => p.Amount));
            _last.Text = mine.Count > 0 ? PageStyle.Date(mine[0].When) : "No payments yet";
            _next.Text = PageStyle.Date(rec.ValidUntil);
        }
    }

    /// <summary>"Account": the member's digital account details.</summary>
    internal sealed class MyAccountPage : UserControl
    {
        private readonly Func<MemberRecord> _get;
        private readonly CardPanel _card, _info;
        private readonly Label _chip;
        private readonly Label[] _caps = new Label[6];
        private readonly Label[] _vals = new Label[6];
        private readonly Label _note;

        public MyAccountPage(Func<MemberRecord> getRecord)
        {
            _get = getRecord;
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            _card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _card.Controls.Add(PageParts.CardTitle("MY DETAILS"));
            string[] captions = { "Name", "Member ID", "Mobile number", "Email", "Plan", "Valid until" };
            for (int i = 0; i < captions.Length; i++)
            {
                _caps[i] = PageStyle.MakeLabel(captions[i], PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                _vals[i] = PageStyle.MakeLabel("", PageStyle.BodyStrong(14), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleRight);
                _card.Controls.Add(_caps[i]);
                _card.Controls.Add(_vals[i]);
            }
            _chip = PageStyle.MakeLabel("", PageStyle.BodyStrong(13), PageStyle.Green, PageStyle.GreenTint, ContentAlignment.MiddleCenter);
            _card.Controls.Add(_chip);
            _card.Resize += delegate { LayoutCard(); };

            _info = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            _info.Controls.Add(PageParts.CardTitle("YOUR DIGITAL ACCOUNT"));
            _note = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextPrimary, Color.White, ContentAlignment.TopLeft);
            _note.AutoEllipsis = false;
            _info.Controls.Add(_note);
            _info.Resize += delegate { _note.SetBounds(PageStyle.S(24), PageStyle.S(72), Math.Max(0, _info.ClientSize.Width - PageStyle.S(48)), Math.Max(0, _info.ClientSize.Height - PageStyle.S(96))); };

            var infoHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(400), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(24), 0, 0, 0) };
            infoHost.Controls.Add(_info);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(_card);      // Fill first,
            content.Controls.Add(infoHost);   // then Right

            Button edit = PageStyle.MakeButton("Edit contact details", true);
            edit.Click += delegate
            {
                MemberRecord rec = _get();
                if (rec == null) { return; }
                using (var dialog = new ContactDialog(rec))
                {
                    dialog.ShowDialog(FindForm());
                }
            };

            Controls.Add(content);
            Controls.Add(PageParts.MakeHeader("ACCOUNT", "Your digital membership account and contact details", edit, PageStyle.S(230)));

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
            MemberRecord rec = _get();
            if (rec == null)
            {
                return;
            }
            _vals[0].Text = rec.Name;
            _vals[1].Text = rec.Id;
            _vals[2].Text = rec.Phone;
            _vals[3].Text = string.IsNullOrEmpty(rec.Email) ? "Not added" : rec.Email;
            _vals[4].Text = rec.Plan;
            _vals[5].Text = PageStyle.Date(rec.ValidUntil);
            string status = PageData.StatusText(PageData.StatusOf(rec));
            _chip.Text = status;
            _chip.ForeColor = PageStyle.StatusColor(status);
            _chip.BackColor = PageStyle.StatusTint(status);
            _note.Text = "Your account is linked to the FitDesk Central system, so the front desk sees your plan and expiry date the moment you pay. " +
                         "No plastic card is needed: your member ID and barcode are on the My Card page." +
                         Environment.NewLine + Environment.NewLine +
                         "To change your name, ask the front desk. To change your plan, renew a different one on the My Plan page.";
            LayoutCard();
        }

        private void LayoutCard()
        {
            int pad = PageStyle.S(24);
            int w = _card.ClientSize.Width - pad * 2;
            if (w <= 0)
            {
                return;
            }
            int y = PageStyle.S(76);
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].SetBounds(pad, y, PageStyle.S(150), PageStyle.S(30));
                _vals[i].SetBounds(pad + PageStyle.S(150), y, w - PageStyle.S(150), PageStyle.S(30));
                y += PageStyle.S(46);
            }
            _chip.SetBounds(pad, y + PageStyle.S(6), PageStyle.S(140), PageStyle.S(30));
        }
    }

    // ================================================================== the member's window

    /// <summary>
    /// The member's own window. Section "Membership": My Card, My Plan, Payments, Account.
    /// Section "Training": Book Trainer, My Workouts, Progress, Trainer Payments.
    /// </summary>
    internal sealed class MemberPortalForm : PortalShell
    {
        private readonly Member _member;
        private readonly DataBridge _bridge;

        public MemberPortalForm(Member member)
        {
            if (member == null)
            {
                throw new ArgumentNullException("member");
            }
            _member = member;
            _bridge = new DataBridge(MockData.Members);

            Func<MemberRecord> get = CurrentRecord;
            string id = member.Id;
            Build("FitDesk Central - My Membership", member.Name, "Member  \u00B7  " + member.Id, new List<NavEntry>
            {
                NavEntry.Section("Membership"),
                NavEntry.Page("My Card", delegate { return new MyCardPage(get, ShowPage); }),
                NavEntry.Page("My Plan", delegate { return new MyPlanPage(get); }),
                NavEntry.Page("Payments", delegate { return new MyPaymentsPage(get); }),
                NavEntry.Page("Account", delegate { return new MyAccountPage(get); }),
                NavEntry.Section("Training"),
                NavEntry.Page("Book Trainer", delegate { return new BookTrainerPage(id); }),
                NavEntry.Page("My Workouts", delegate { return new MyWorkoutsPage(id); }),
                NavEntry.Page("Progress", delegate { return new MyProgressPage(id); }),
                NavEntry.Page("Trainer Payments", delegate { return new TrainerPaymentsPage(id, ShowPage); })
            });
        }

        private MemberRecord CurrentRecord()
        {
            return PageData.Members.FirstOrDefault(m => m.Id == _member.Id);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _bridge.Dispose();
            base.OnFormClosed(e);
        }
    }
}