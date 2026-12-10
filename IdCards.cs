// FitDesk Central - ID cards for members and trainers (front and back), and the trainer "My ID" page.
//
// The card is drawn in code in a fixed 300 x 450 design space and scaled to any size, so it stays sharp
// on every Windows display scaling. The barcode is drawn at real pixel size so scanners can read it.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using FitDeskCentral.Pages;
using FitDeskCentral.Training;

namespace FitDeskCentral.Portal
{
    /// <summary>What is printed on one ID card.</summary>
    internal sealed class IdCardInfo
    {
        public string Kind;                                   // "MEMBER" or "TRAINER"
        public string Name;
        public string IdNo;
        public string[] Labels = new string[4];               // the four lines on the front
        public string[] Values = new string[4];
        public string AccessText = "ACCESS ALL AREAS";        // text in the orange bar at the bottom
        public bool Warning;                                  // true = red bar (plan expired)
        public string Code;                                   // verification code on the back
        public string[] Details = new string[0];              // bullet lines on the back
        public Image Photo;                                   // null = silhouette

        public static IdCardInfo ForMember(MemberRecord rec)
        {
            PlanRecord plan = PageData.FindPlan(rec.Plan);
            string tier = plan != null ? plan.Tier : (rec.Plan ?? "").Split(' ')[0];
            bool expired = PageData.StatusOf(rec) == MemberStatus.Expired;
            var c = new IdCardInfo
            {
                Kind = "MEMBER",
                Name = (rec.Name ?? "").ToUpperInvariant(),
                IdNo = rec.Id,
                Code = AccountStore.CodeOf(rec.Id),
                Photo = PhotoStore.Get(rec.Id),
                Warning = expired,
                AccessText = expired ? "PLAN EXPIRED" : string.Equals(tier, "Gold", StringComparison.OrdinalIgnoreCase) ? "ACCESS ALL AREAS" : "GYM FLOOR ACCESS",
                Details = new[]
                {
                    "Access to the gym equipment, classes and facilities included in your plan",
                    "Non-transferable. Show this ID when staff ask for it",
                    "The FitDesk Central front desk can renew your plan and replace a lost ID",
                    "Forgot your password? Use the verification code below on the sign-in screen"
                }
            };
            c.Labels = new[] { "NAME:", "MEMBER TYPE:", "ID NO:", "EXPIRY:" };
            c.Values = new[] { c.Name, (rec.Plan ?? "").ToUpperInvariant(), rec.Id, rec.ValidUntil.ToString("MM/yyyy", CultureInfo.InvariantCulture) };
            return c;
        }

        public static IdCardInfo ForTrainer(TrainerRecord t)
        {
            var c = new IdCardInfo
            {
                Kind = "TRAINER",
                Name = (t.Name ?? "").ToUpperInvariant(),
                IdNo = t.Id,
                Code = AccountStore.CodeOf(t.Id),
                Photo = PhotoStore.Get(t.Id),
                AccessText = "ACCESS ALL AREAS",
                Details = new[]
                {
                    "Access to all gym areas while on duty",
                    "Non-transferable. Show this ID when staff ask for it",
                    "Manage your schedule, clients and earnings in the Trainer window",
                    "Forgot your password? Use the verification code below on the sign-in screen"
                }
            };
            c.Labels = new[] { "NAME:", "ROLE:", "ID NO:", "SPECIALTY:" };
            c.Values = new[] { c.Name, "PERSONAL TRAINER", t.Id, (t.Specialty ?? "").ToUpperInvariant() };
            return c;
        }
    }

    internal static class IdCardRenderer
    {
        public const float LW = 300f, LH = 450f;     // the design space

        private static readonly Color Orange = ColorTranslator.FromHtml("#FF5A00");
        private static readonly Color Muted = ColorTranslator.FromHtml("#A9ADB8");
        private static readonly Color Dark = ColorTranslator.FromHtml("#0E0E12");

        private static Font F(string family, float px, FontStyle style)
        {
            return new Font(family, px, style, GraphicsUnit.Pixel);
        }

        private static void Text(Graphics g, string s, Font f, Color color, float x, float y, float w, float h, StringAlignment align)
        {
            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { Alignment = align, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            using (var br = new SolidBrush(color))
            {
                g.DrawString(s ?? "", f, br, new RectangleF(x, y, w, h), sf);
            }
        }

        private static void Poly(Graphics g, Color color, params PointF[] pts)
        {
            using (var br = new SolidBrush(color))
            {
                g.FillPolygon(br, pts);
            }
        }

        /// <summary>Dark rounded card with the orange stripes. Leaves a clip set to the card shape.</summary>
        private static GraphicsPath Background(Graphics g, bool front)
        {
            GraphicsPath card = CardRenderer.RoundRect(new Rectangle(0, 0, 299, 449), 16);
            using (var grad = new LinearGradientBrush(new RectangleF(0, 0, LW, LH), ColorTranslator.FromHtml("#1D1D23"), Dark, 90f))
            {
                g.FillPath(grad, card);
            }
            g.SetClip(card, CombineMode.Intersect);

            // diagonal stripes
            Poly(g, Orange, new PointF(0, 0), new PointF(132, 0), new PointF(114, 14), new PointF(0, 14));
            Poly(g, Orange, new PointF(142, 0), new PointF(160, 0), new PointF(142, 14), new PointF(124, 14));
            if (front)
            {
                Poly(g, Color.FromArgb(235, Orange), new PointF(300, 100), new PointF(300, 188), new PointF(262, 228), new PointF(262, 138));
                Poly(g, Color.FromArgb(200, Orange), new PointF(0, 150), new PointF(0, 214), new PointF(30, 184), new PointF(30, 150));
                Poly(g, Color.FromArgb(40, 255, 255, 255), new PointF(236, 14), new PointF(300, 14), new PointF(300, 60), new PointF(262, 60));
            }
            else
            {
                Poly(g, Color.FromArgb(40, 255, 255, 255), new PointF(236, 14), new PointF(300, 14), new PointF(300, 60), new PointF(262, 60));
                Poly(g, Orange, new PointF(300, 450), new PointF(190, 450), new PointF(206, 436), new PointF(300, 436));
            }
            return card;
        }

        private static void Begin(Graphics g, Rectangle b)
        {
            float k = b.Width / LW;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.TranslateTransform(b.X, b.Y);
            g.ScaleTransform(k, k);
        }

        private static void Outline(Graphics g, GraphicsPath card)
        {
            g.ResetClip();
            using (var pen = new Pen(ColorTranslator.FromHtml("#3A3A44"), 1.2f))
            {
                g.DrawPath(pen, card);
            }
        }

        // ------------------------------------------------------------ front

        public static void RenderFront(Graphics g, Rectangle b, IdCardInfo c)
        {
            GraphicsState state = g.Save();
            Begin(g, b);
            string display = PageStyle.DisplayFamily, body = PageStyle.BodyFamily;
            GraphicsPath card = Background(g, true);

            // logo: a small dumbbell and the gym name
            using (var grey = new SolidBrush(ColorTranslator.FromHtml("#C9CBD2")))
            {
                g.FillRectangle(grey, 20, 31, 18, 4);
                g.FillRectangle(grey, 10, 24, 6, 18);
                g.FillRectangle(grey, 16, 27, 4, 12);
                g.FillRectangle(grey, 42, 24, 6, 18);
                g.FillRectangle(grey, 38, 27, 4, 12);
            }
            using (Font f1 = F(display, 19, FontStyle.Bold), f2 = F(body, 9, FontStyle.Bold))
            {
                Text(g, "FITDESK CENTRAL", f1, Color.White, 58, 22, 200, 24, StringAlignment.Near);
                Text(g, "GYM & FITNESS CLUB", f2, Muted, 58, 44, 200, 14, StringAlignment.Near);
            }

            using (Font f = F(display, 20, FontStyle.Bold))
            {
                Text(g, c.Kind + " ID", f, Color.White, 0, 74, LW, 26, StringAlignment.Center);
            }

            // photo frame with a placeholder silhouette
            var frame = new Rectangle(90, 110, 120, 150);
            using (GraphicsPath fp = CardRenderer.RoundRect(frame, 8))
            {
                using (var br = new SolidBrush(ColorTranslator.FromHtml("#D9DADF"))) { g.FillPath(br, fp); }
                GraphicsState inner = g.Save();
                g.SetClip(fp, CombineMode.Intersect);
                if (c.Photo != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(c.Photo, frame);                    // the photo set by the front desk
                }
                else
                {
                    using (var dark = new SolidBrush(ColorTranslator.FromHtml("#3B3B42")))
                    {
                        g.FillEllipse(dark, 128, 130, 44, 50);      // head
                        g.FillEllipse(dark, 100, 188, 100, 90);     // shoulders
                    }
                }
                using (var bar = new SolidBrush(Color.FromArgb(235, Dark)))
                {
                    g.FillRectangle(bar, frame.X, frame.Bottom - 26, frame.Width, 26);
                }
                g.Restore(inner);
                using (var pen = new Pen(Orange, 3f)) { g.DrawPath(pen, fp); }
            }
            using (Font f = F(display, 16, FontStyle.Bold))
            {
                Text(g, c.Kind, f, Orange, frame.X, frame.Bottom - 26, frame.Width, 26, StringAlignment.Center);
            }

            // the four lines of details
            float y = 280;
            using (Font lf = F(body, 12, FontStyle.Bold), vf = F(body, 12, FontStyle.Bold))
            {
                for (int i = 0; i < 4; i++)
                {
                    float lw = g.MeasureString(c.Labels[i], lf, 1000, StringFormat.GenericTypographic).Width;
                    Text(g, c.Labels[i], lf, Orange, 24, y, lw + 4, 22, StringAlignment.Near);
                    Color vc = (i == 3 && c.Warning) ? ColorTranslator.FromHtml("#FF6B6B") : Color.White;
                    Text(g, c.Values[i], vf, vc, 24 + lw + 6, y, LW - 24 - lw - 6 - 18, 22, StringAlignment.Near);
                    y += 24;
                }
            }

            // bottom bar, chip and shield
            Color bar2 = c.Warning ? ColorTranslator.FromHtml("#C8232C") : Orange;
            Poly(g, bar2, new PointF(0, 404), new PointF(214, 404), new PointF(196, 450), new PointF(0, 450));
            using (Font f = F(body, 13, FontStyle.Bold))
            {
                Text(g, c.AccessText, f, c.Warning ? Color.White : Dark, 18, 412, 182, 34, StringAlignment.Near);
            }
            using (GraphicsPath chip = CardRenderer.RoundRect(new Rectangle(228, 416, 30, 24), 4))
            using (var br = new SolidBrush(ColorTranslator.FromHtml("#B9BBC4")))
            using (var pen = new Pen(ColorTranslator.FromHtml("#6E707A"), 1f))
            {
                g.FillPath(br, chip);
                g.DrawLine(pen, 228, 428, 258, 428);
                g.DrawLine(pen, 243, 416, 243, 440);
            }
            using (var pen = new Pen(Color.FromArgb(200, 255, 255, 255), 1.6f))
            {
                g.DrawPolygon(pen, new[] { new PointF(268, 417), new PointF(278, 413), new PointF(288, 417), new PointF(288, 430), new PointF(278, 441), new PointF(268, 430) });
                g.DrawLines(pen, new[] { new PointF(273, 427), new PointF(277, 431), new PointF(283, 423) });
            }

            Outline(g, card);
            card.Dispose();
            g.Restore(state);
        }

        // ------------------------------------------------------------ back

        public static void RenderBack(Graphics g, Rectangle b, IdCardInfo c)
        {
            GraphicsState state = g.Save();
            Begin(g, b);
            string display = PageStyle.DisplayFamily, body = PageStyle.BodyFamily;
            GraphicsPath card = Background(g, false);
            float k = b.Width / LW;

            using (Font f = F(display, 18, FontStyle.Bold))
            {
                Text(g, c.Kind + " ID  \u00B7  INFORMATION", f, Orange, 22, 24, 260, 28, StringAlignment.Near);
            }

            using (Font lf = F(body, 12, FontStyle.Bold), tf = F(body, 10.5f, FontStyle.Regular))
            using (var white = new SolidBrush(Color.FromArgb(235, 235, 240)))
            {
                Text(g, "DETAILS:", lf, Orange, 24, 64, 200, 18, StringAlignment.Near);
                float y = 88;
                foreach (string line in c.Details)
                {
                    string t = "\u2022  " + line;
                    SizeF size = g.MeasureString(t, tf, 252);
                    g.DrawString(t, tf, white, new RectangleF(24, y, 252, size.Height));
                    y += size.Height + 5;
                }
            }

            // verification code box
            using (Font lf = F(body, 12, FontStyle.Bold))
            {
                Text(g, "VERIFICATION CODE:", lf, Orange, 24, 252, 250, 18, StringAlignment.Near);
            }
            var box = new Rectangle(24, 274, 252, 78);
            using (GraphicsPath bp = CardRenderer.RoundRect(box, 8))
            {
                using (var br = new SolidBrush(ColorTranslator.FromHtml("#241309"))) { g.FillPath(br, bp); }
                using (var pen = new Pen(Orange, 2f)) { g.DrawPath(pen, bp); }
            }
            using (Font sm = F(body, 10, FontStyle.Bold), big = F(body, 20, FontStyle.Bold), idf = F(body, 11, FontStyle.Regular))
            {
                Text(g, "VERIFICATION CODE:", sm, Color.White, 36, 282, 190, 14, StringAlignment.Near);
                Text(g, c.Code ?? "-", big, Color.White, 36, 298, 196, 30, StringAlignment.Near);
                Text(g, "ID NO: " + c.IdNo, idf, Muted, 36, 330, 190, 16, StringAlignment.Near);
            }
            using (var pen = new Pen(Orange, 2f))
            {
                g.DrawEllipse(pen, 238, 296, 30, 30);
                g.DrawLines(pen, new[] { new PointF(245, 311), new PointF(251, 317), new PointF(262, 304) });
            }

            // barcode on a white strip (drawn at real pixel size so a scanner can read it)
            var strip = new Rectangle(24, 364, 252, 50);
            using (GraphicsPath sp = CardRenderer.RoundRect(strip, 6))
            using (var br = new SolidBrush(Color.White))
            {
                g.FillPath(br, sp);
            }
            using (Font sf = F(body, 9, FontStyle.Regular))
            {
                Text(g, c.IdNo, sf, Dark, 24, 399, 252, 14, StringAlignment.Center);
            }
            var device = new Rectangle((int)Math.Round(b.X + 36 * k), (int)Math.Round(b.Y + 369 * k), (int)Math.Round(228 * k), (int)Math.Round(26 * k));
            GraphicsState gs = g.Save();
            g.ResetTransform();
            Code39.Draw(g, c.IdNo ?? "", device, Color.Black, Color.White);
            g.Restore(gs);

            using (Font f = F(body, 9, FontStyle.Bold))
            {
                Text(g, "IF FOUND, PLEASE RETURN TO RECEPTION", f, Muted, 0, 420, LW - 60, 14, StringAlignment.Center);
            }

            Outline(g, card);
            card.Dispose();
            g.Restore(state);
        }
    }

    /// <summary>The front and the back of an ID card, side by side.</summary>
    internal sealed class IdCardPair : Control
    {
        private IdCardInfo _info = new IdCardInfo { Labels = new[] { "", "", "", "" }, Values = new[] { "", "", "", "" } };
        private readonly int _cardW = PageStyle.S(300);
        private readonly int _cardH = PageStyle.S(450);
        private readonly int _gap = PageStyle.S(24);

        public IdCardPair()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = PageStyle.Page;
            Size = new Size(_cardW * 2 + _gap, _cardH);
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal IdCardInfo Info
        {
            get { return _info; }
            set { if (value != null) { _info = value; Invalidate(); } }
        }

        /// <summary>Raised when the person clicks the verification code box on the back of the card.</summary>
        public event EventHandler CodeClicked;

        /// <summary>Where the code box is on the screen (the back card, scaled).</summary>
        private Rectangle CodeBox()
        {
            float k = _cardW / IdCardRenderer.LW;
            return new Rectangle(
                (int)Math.Round(_cardW + _gap + 24 * k), (int)Math.Round(274 * k),
                (int)Math.Round(252 * k), (int)Math.Round(78 * k));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = CodeBox().Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (CodeBox().Contains(e.Location) && CodeClicked != null)
            {
                CodeClicked(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            IdCardRenderer.RenderFront(e.Graphics, new Rectangle(0, 0, _cardW, _cardH), _info);
            IdCardRenderer.RenderBack(e.Graphics, new Rectangle(_cardW + _gap, 0, _cardW, _cardH), _info);
        }
    }

    /// <summary>Copies text to the clipboard and shows "Copied!" on the button for two seconds.</summary>
    internal static class IdCardCopy
    {
        public const string ButtonText = "Copy verification code";

        public static Button MakeButton()
        {
            return PageStyle.MakeButton(ButtonText, false);
        }

        /// <summary>Copies the verification code printed on the back of the card.</summary>
        public static void Copy(IdCardPair card, Button button)
        {
            CopyText(card.Info.Code, button, ButtonText);
        }

        public static void CopyText(string text, Button button, string originalCaption)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception)
            {
                MessageBox.Show("It could not be copied (the clipboard is busy). Please try again.",
                    "FitDesk", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            button.Text = "Copied!";
            var timer = new System.Windows.Forms.Timer { Interval = 2000 };
            timer.Tick += delegate
            {
                timer.Stop();
                timer.Dispose();
                if (!button.IsDisposed) { button.Text = originalCaption; }
            };
            timer.Start();
        }
    }

    /// <summary>Choosing and removing the picture on an ID card. Only the front desk window calls this.</summary>
    internal static class IdPhotoPicker
    {
        /// <summary>Asks for a picture file and saves it as the photo of this ID. Returns true when the photo changed.</summary>
        public static bool Change(IWin32Window owner, string personId)
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "Choose a photo for the ID card",
                Filter = "Pictures (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp",
                CheckFileExists = true
            })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) { return false; }

                string error;
                Image picture = PhotoStore.LoadFile(dialog.FileName, out error);
                if (picture == null)
                {
                    MessageBox.Show(owner, error, "ID photo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                using (picture)
                {
                    if (!PhotoStore.Set(personId, picture, out error))
                    {
                        MessageBox.Show(owner, error, "ID photo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return false;
                    }
                }
                return true;
            }
        }

        public static bool Remove(IWin32Window owner, string personId)
        {
            if (MessageBox.Show(owner, "Remove the photo from this ID card?", "ID photo",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return false;
            }
            PhotoStore.Remove(personId);
            return true;
        }
    }

    /// <summary>
    /// Front desk: shows an ID card (front and back) with buttons to copy the ID and the verification code,
    /// and to change or remove the photo. Only the front desk window opens this dialog.
    /// </summary>
    internal sealed class IdCardDialog : Form
    {
        private readonly string _personId;
        private readonly Func<IdCardInfo> _build;
        private readonly IdCardPair _cards;

        public static IdCardDialog ForMember(MemberRecord m)
        {
            return new IdCardDialog(m.Name, m.Id + "   \u00B7   " + m.Plan, m.Id, delegate { return IdCardInfo.ForMember(m); }, "member");
        }

        public static IdCardDialog ForTrainer(TrainerRecord t)
        {
            return new IdCardDialog(t.Name, t.Id + "   \u00B7   " + t.Specialty, t.Id, delegate { return IdCardInfo.ForTrainer(t); }, "trainer");
        }

        private IdCardDialog(string name, string subtitle, string personId, Func<IdCardInfo> build, string who)
        {
            _personId = personId;
            _build = build;

            AutoScaleMode = AutoScaleMode.None;
            Text = "ID card";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = PageStyle.Page;
            AutoScroll = true;

            int pad = PageStyle.S(24), y = pad;

            Label title = PageStyle.MakeLabel(name, PageStyle.Display(28), PageStyle.TextPrimary, PageStyle.Page, ContentAlignment.MiddleLeft);
            title.SetBounds(pad, y, PageStyle.S(620), PageStyle.S(40));
            Controls.Add(title);
            y = title.Bottom;

            Label sub = PageStyle.MakeLabel(subtitle, PageStyle.Body(14), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.MiddleLeft);
            sub.SetBounds(pad, y, PageStyle.S(620), PageStyle.S(24));
            Controls.Add(sub);
            y = sub.Bottom + PageStyle.S(16);

            _cards = new IdCardPair { Info = build(), Location = new Point(pad, y) };
            Controls.Add(_cards);
            y = _cards.Bottom + PageStyle.S(16);

            int h = PageStyle.S(48), gap = PageStyle.S(12);

            Button copyId = PageStyle.MakeButton("Copy ID", false);
            Button copyCode = IdCardCopy.MakeButton();
            Button close = PageStyle.MakeButton("Close", true);
            close.DialogResult = DialogResult.Cancel;
            copyId.SetBounds(pad, y, PageStyle.S(170), h);
            copyCode.SetBounds(copyId.Right + gap, y, PageStyle.S(260), h);
            close.SetBounds(_cards.Right - PageStyle.S(150), y, PageStyle.S(150), h);
            copyId.Click += delegate { IdCardCopy.CopyText(personId, copyId, "Copy ID"); };
            copyCode.Click += delegate { IdCardCopy.Copy(_cards, copyCode); };
            _cards.CodeClicked += delegate { IdCardCopy.Copy(_cards, copyCode); };
            Controls.Add(copyId);
            Controls.Add(copyCode);
            Controls.Add(close);
            y = close.Bottom + gap;

            Button changePhoto = PageStyle.MakeButton("Change photo", false);
            Button removePhoto = PageStyle.MakeButton("Remove photo", false);
            changePhoto.SetBounds(pad, y, PageStyle.S(170), h);
            removePhoto.SetBounds(changePhoto.Right + gap, y, PageStyle.S(170), h);
            changePhoto.Click += delegate { if (IdPhotoPicker.Change(this, _personId)) { _cards.Info = _build(); } };
            removePhoto.Click += delegate { if (IdPhotoPicker.Remove(this, _personId)) { _cards.Info = _build(); } };
            Controls.Add(changePhoto);
            Controls.Add(removePhoto);
            y = changePhoto.Bottom + PageStyle.S(10);

            Label note = PageStyle.MakeLabel(
                "The verification code resets this " + who + "'s password. Share it only with the " + who + " after checking their identity. " +
                "Only front desk staff can change the photo.",
                PageStyle.Body(12), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.TopLeft);
            note.AutoEllipsis = false;
            note.SetBounds(pad, y, _cards.Width, PageStyle.S(40));
            Controls.Add(note);
            y = note.Bottom + pad;

            CancelButton = close;
            int maxHeight = Screen.PrimaryScreen.WorkingArea.Height - PageStyle.S(80);
            bool scrolls = y > maxHeight;
            ClientSize = new Size(_cards.Right + pad + (scrolls ? SystemInformation.VerticalScrollBarWidth : 0), Math.Min(y, maxHeight));
        }
    }

    /// <summary>Trainer window page "My ID": the trainer's ID card, front and back.</summary>
    internal sealed class TrainerIdPage : UserControl
    {
        public TrainerIdPage(TrainerRecord trainer)
        {
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, AutoScroll = true };
            var cards = new IdCardPair { Info = IdCardInfo.ForTrainer(trainer), Location = new Point(0, PageStyle.S(24)) };
            Button copy = IdCardCopy.MakeButton();
            copy.SetBounds(0, cards.Bottom + PageStyle.S(16), PageStyle.S(260), PageStyle.S(48));
            copy.Click += delegate { IdCardCopy.Copy(cards, copy); };
            cards.CodeClicked += delegate { IdCardCopy.Copy(cards, copy); };

            Label note = PageStyle.MakeLabel(
                "The verification code on the back of your ID is used to reset your password with \"Forgot password\" on the sign-in screen. Click the code box or the button to copy it. Keep it private.",
                PageStyle.Body(14), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.TopLeft);
            note.AutoEllipsis = false;
            note.SetBounds(0, copy.Bottom + PageStyle.S(12), PageStyle.S(624), PageStyle.S(60));
            content.Controls.Add(cards);
            content.Controls.Add(copy);
            content.Controls.Add(note);

            Controls.Add(content); // Fill first, then the header on top
            Controls.Add(PageParts.MakeHeader("MY ID CARD", "Your trainer ID card.", null, 0));
        }
    }
}
