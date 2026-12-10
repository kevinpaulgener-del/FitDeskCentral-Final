using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Media;
using System.Windows.Forms;

namespace FitDeskCentral
{
    public partial class CheckInForm : Form
    {
        private const int Capacity = 200;

        private readonly List<Member> _members = MockData.Members;
        private readonly Random _rng = new Random();
        private readonly Font _nameFont = new Font(Theme.BodyFont, 9.5F, FontStyle.Bold);
        private readonly Font _subFont = new Font(Theme.BodyFont, 8F);
        private readonly Font _chipFont = new Font(Theme.BodyFont, 8F, FontStyle.Bold);

        private Member _selected;
        private Control _page; // the Members or Billing page on screen (null = the Check-in screen)
        private int _occupancy = 0;
        private int _peak = 0;
        private string _peakTime = "--:--";
        private Button _undoButton;
        private Button navTrainers;

        /// <summary>True when the user chose "Sign out" (so the login form should reappear).</summary>
        public bool SignedOut { get; private set; }

        public CheckInForm()
        {
            InitializeComponent();

            Theme.StyleButton(btnCheckIn, true);
            btnCheckIn.Font = new Font(Theme.BodyFont, 10F, FontStyle.Bold);
            StyleNav(navCheckIn, true);
            StyleNav(navMembers, false);
            StyleNav(navBilling, false);
            StyleNav(navPlans, false);

            // the "Trainers" tab, added under Plans (same size, same spacing as the other tabs)
            navTrainers = new Button { Name = "navTrainers", Text = "Trainers", TabIndex = navPlans.TabIndex + 1 };
            navTrainers.Size = navPlans.Size;
            navTrainers.Anchor = navPlans.Anchor;
            navTrainers.Location = new Point(navPlans.Left, navPlans.Bottom + (navPlans.Top - navBilling.Bottom));
            sidebarPanel.Controls.Add(navTrainers);
            navTrainers.Click += NavButton_Click;
            StyleNav(navTrainers, false);
            ConfigureGrid();

            // Buttons that live inside the AccessCard controls
            grantedCard.PrimaryButton.Click += (s, e) => ShowProfile(grantedCard.Current);
            deniedCard.PrimaryButton.Click += RenewPlan_Click;
            deniedCard.SecondaryButton.Click += ManagerOverride_Click;

            Theme.SetCue(txtHeaderSearch, "Search members, trainers, invoices");
            Theme.SetCue(txtCheckIn, "Member ID, name or phone");

            // Renewals and edits made on the Members / Billing pages are written back to the Check-in data.
            Pages.PageData.Changed += PageDataChanged;

            // Undo button under the audit log (for a check-in made for the wrong member)
            _undoButton = new Button { Text = "Undo selected check-in (or the last one)" };
            Theme.StyleButton(_undoButton, false);
            _undoButton.Click += UndoCheckIn_Click;
            auditCard.Controls.Add(_undoButton);
            gridLog.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            auditCard.Resize += delegate { LayoutAudit(); };
            LayoutAudit();
        }

        /// <summary>Keeps the log table and the Undo button inside the audit card.</summary>
        private void LayoutAudit()
        {
            if (_undoButton == null) return;
            int gap = gridLog.Left;
            int h = LogicalToDeviceUnits(38);
            _undoButton.SetBounds(gap, auditCard.ClientSize.Height - gap - h, auditCard.ClientSize.Width - gap * 2, h);
            gridLog.Height = Math.Max(LogicalToDeviceUnits(80), _undoButton.Top - gap / 2 - gridLog.Top);
        }

        // ---------- setup ----------

        private void CheckInForm_Load(object sender, EventArgs e)
        {
            LayoutAudit();
            LoadTodayLog();
            UpdateCapacity();
            UpdateClock();

            grantedCard.ShowEmpty();
            deniedCard.ShowEmpty();

            txtCheckIn.Focus();
        }

        private static void StyleNav(Button b, bool active)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Theme.SidebarActive;
            b.FlatAppearance.MouseDownBackColor = Theme.SidebarActive;
            b.BackColor = active ? Theme.SidebarActive : Theme.Ink;
            b.ForeColor = active ? Color.White : Color.FromArgb(180, 180, 190);
            b.Font = new Font(Theme.BodyFont, 9.5F, FontStyle.Bold);
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.Padding = new Padding(14, 0, 0, 0);
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
        }

        private void ConfigureGrid()
        {
            gridLog.EnableHeadersVisualStyles = false;
            gridLog.BackgroundColor = Color.White;
            gridLog.BorderStyle = BorderStyle.None;
            gridLog.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            gridLog.GridColor = Color.FromArgb(236, 236, 239);
            gridLog.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            gridLog.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            gridLog.ColumnHeadersHeight = 30;
            gridLog.RowTemplate.Height = 36;

            var hs = gridLog.ColumnHeadersDefaultCellStyle;
            hs.BackColor = Color.White;
            hs.ForeColor = Theme.Muted;
            hs.Font = new Font(Theme.BodyFont, 7.5F, FontStyle.Bold);
            hs.SelectionBackColor = Color.White;
            hs.SelectionForeColor = Theme.Muted;

            var ds = gridLog.DefaultCellStyle;
            ds.BackColor = Color.White;
            ds.ForeColor = Theme.Ink;
            ds.Font = new Font(Theme.BodyFont, 8.5F);
            ds.SelectionBackColor = Color.White;
            ds.SelectionForeColor = Theme.Ink;
        }

        // ---------- clock ----------

        private void clockTimer_Tick(object sender, EventArgs e)
        {
            UpdateClock();
        }

        private void UpdateClock()
        {
            DateTime n = DateTime.Now;
            subTitleLabel.Text = "Gate 1 - Front counter   |   " + n.ToString("ddd, MMM d, yyyy") + "   " + n.ToString("HH:mm:ss");
        }

        // ---------- search / matches ----------

        private void txtCheckIn_TextChanged(object sender, EventArgs e)
        {
            RefreshMatches();
        }

        private void RefreshMatches()
        {
            string q = txtCheckIn.Text.Trim();
            bool numeric = q.Length > 0 && q.All(c => char.IsDigit(c) || c == ' ' || c == '-' || c == '+');
            string digits = new string(q.Where(char.IsDigit).ToArray());

            IEnumerable<Member> hits = Enumerable.Empty<Member>();
            if (q.Length > 0)
            {
                hits = _members.Where(m =>
                    m.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    m.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (numeric && digits.Length >= 3 && new string(m.Phone.Where(char.IsDigit).ToArray()).Contains(digits)))
                    .Take(8);
            }

            lstMatches.BeginUpdate();
            lstMatches.Items.Clear();
            foreach (var m in hits) lstMatches.Items.Add(m);
            lstMatches.EndUpdate();

            if (lstMatches.Items.Count > 0)
            {
                lstMatches.SelectedIndex = 0;
                lblHint.Text = "Enter checks in the highlighted member. Use the up and down arrow keys to pick another match.";
            }
            else
            {
                lblHint.Text = q.Length == 0 ? "Start typing to find a member." : "No matching members.";
            }
        }

        private void lstMatches_SelectedIndexChanged(object sender, EventArgs e)
        {
            _selected = lstMatches.SelectedItem as Member;
        }

        private void lstMatches_DoubleClick(object sender, EventArgs e)
        {
            DoCheckIn();
        }

        private void txtCheckIn_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                DoCheckIn();
            }
            else if (e.KeyCode == Keys.Down && lstMatches.Items.Count > 0)
            {
                e.SuppressKeyPress = true;
                lstMatches.SelectedIndex = Math.Min(lstMatches.Items.Count - 1, lstMatches.SelectedIndex + 1);
            }
            else if (e.KeyCode == Keys.Up && lstMatches.Items.Count > 0)
            {
                e.SuppressKeyPress = true;
                lstMatches.SelectedIndex = Math.Max(0, lstMatches.SelectedIndex - 1);
            }
        }

        private void btnCheckIn_Click(object sender, EventArgs e)
        {
            DoCheckIn();
        }

        private void lstMatches_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var m = (Member)lstMatches.Items[e.Index];
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var bg = new SolidBrush(sel ? Theme.OrangeSoft : Color.White))
                g.FillRectangle(bg, e.Bounds);
            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

            var av = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 7, 32, 32);
            using (var b = new SolidBrush(sel ? Theme.Orange : Theme.Chip))
                g.FillEllipse(b, av);
            TextRenderer.DrawText(g, m.Initials, _chipFont, av, sel ? Color.White : Theme.Ink, center);

            TextRenderer.DrawText(g, m.Name, _nameFont, new Point(e.Bounds.Left + 52, e.Bounds.Top + 5), Theme.Ink, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, m.Id + "  |  " + m.Plan, _subFont, new Point(e.Bounds.Left + 52, e.Bounds.Top + 25), Theme.Muted, TextFormatFlags.NoPadding);

            var chip = new Rectangle(e.Bounds.Right - 14 - 62, e.Bounds.Top + 12, 62, 22);
            using (var path = Theme.RoundRect(chip, 11))
            using (var b = new SolidBrush(m.IsActive ? Theme.GreenPill : Theme.RedPill))
                g.FillPath(b, path);
            TextRenderer.DrawText(g, m.IsActive ? "Active" : "Expired", _chipFont, chip, m.IsActive ? Theme.Green : Theme.Red, center);
        }

        // ---------- check-in logic (mock) ----------

        private void DoCheckIn()
        {
            if (_selected == null)
            {
                SystemSounds.Beep.Play();
                return;
            }

            Member m = _selected;
            DateTime now = DateTime.Now;
            bool ok = m.IsActive;

            RecordCheckIn(now, m, ok, ok ? "Active plan" : "Plan expired");

            if (ok)
            {
                _occupancy = Math.Min(Capacity, _occupancy + 1);
                if (_occupancy > _peak) { _peak = _occupancy; _peakTime = now.ToString("HH:mm"); }
                grantedCard.ShowMember(m, now);
                UpdateCapacity();
            }
            else
            {
                deniedCard.ShowMember(m, now);
            }
            grantedCard.Emphasize(ok);
            deniedCard.Emphasize(!ok);
            SetGate(ok);

            txtCheckIn.Focus();
            txtCheckIn.SelectAll();
        }

        private void SetGate(bool released)
        {
            pillGate.Text = released ? "Gate 1 released" : "Gate 1 locked";
            pillGate.FillColor = released ? Theme.GreenPill : Theme.RedPill;
            pillGate.ForeColor = released ? Theme.Green : Theme.Red;
            gateTimer.Stop();
            gateTimer.Start();
        }

        private void gateTimer_Tick(object sender, EventArgs e)
        {
            gateTimer.Stop();
            pillGate.Text = "Gate 1 ready";
            pillGate.FillColor = Theme.GreenPill;
            pillGate.ForeColor = Theme.Green;
        }

        private void UpdateCapacity()
        {
            int pct = (int)Math.Round(_occupancy * 100.0 / Capacity);
            lblCount.Text = _occupancy.ToString();
            lblOf.Left = lblCount.Right - 6;
            lblOf.Top = lblCount.Bottom - lblOf.Height - 8;
            barCapacity.Maximum = Capacity;
            barCapacity.Value = _occupancy;
            lblPercent.Text = pct + "% full";
            lblPeak.Text = "Peak today: " + _peak + " at " + _peakTime;

            if (pct >= 100)
            {
                pillStatus.Text = "Full"; pillStatus.FillColor = Theme.RedPill; pillStatus.ForeColor = Theme.Red;
            }
            else if (pct >= 85)
            {
                pillStatus.Text = "Busy"; pillStatus.FillColor = Theme.AmberPill; pillStatus.ForeColor = Theme.Amber;
            }
            else
            {
                pillStatus.Text = "Normal"; pillStatus.FillColor = Theme.GreenPill; pillStatus.ForeColor = Theme.Green;
            }
        }

        // ---------- audit log ----------

        /// <summary>Shows the result in the log AND saves it to MongoDB.</summary>
        private void RecordCheckIn(DateTime when, Member m, bool granted, string reason)
        {
            string id = Pages.DataStore.SaveCheckIn(when, m.Id, m.Name, granted, reason);
            AddLogRow(new Pages.DataStore.CheckInEntry { Id = id, When = when, MemberId = m.Id, MemberName = m.Name, Granted = granted });
        }

        /// <summary>On startup: refills today's log from MongoDB.</summary>
        private void LoadTodayLog()
        {
            foreach (var entry in Pages.DataStore.LoadCheckIns(DateTime.Today))
            {
                AddLogRow(entry);   // oldest first, so the newest ends on top
            }
            RecalcCapacity();
        }

        /// <summary>
        /// People inside = granted check-ins in the last 2 hours (there is no check-out yet).
        /// Peak = the busiest 2-hour window today. Both are worked out from the log, so Undo corrects them.
        /// </summary>
        private void RecalcCapacity()
        {
            var granted = new List<Pages.DataStore.CheckInEntry>();
            foreach (DataGridViewRow row in gridLog.Rows)
            {
                var en = row.Tag as Pages.DataStore.CheckInEntry;
                if (en != null && en.Granted) { granted.Add(en); }
            }
            granted.Sort((a, b) => a.When.CompareTo(b.When));

            _peak = 0;
            _peakTime = "--:--";
            for (int i = 0; i < granted.Count; i++)
            {
                DateTime from = granted[i].When.AddHours(-2);
                int inside = 0;
                for (int j = 0; j <= i; j++)
                {
                    if (granted[j].When > from) { inside++; }
                }
                if (inside > _peak) { _peak = inside; _peakTime = granted[i].When.ToString("HH:mm"); }
            }
            DateTime now = DateTime.Now;
            _occupancy = Math.Min(Capacity, granted.Count(g => g.When > now.AddHours(-2)));
            UpdateCapacity();
        }

        private void AddLogRow(Pages.DataStore.CheckInEntry entry)
        {
            gridLog.Rows.Insert(0, entry.When.ToString("HH:mm:ss"), entry.MemberName, entry.MemberId, entry.Granted ? "Granted" : "Denied");
            gridLog.Rows[0].Tag = entry;
            if (gridLog.Rows.Count > 200) gridLog.Rows.RemoveAt(gridLog.Rows.Count - 1);
            gridLog.ClearSelection();
            if (gridLog.IsHandleCreated && gridLog.Visible && gridLog.Rows.Count > 0)
            {
                try { gridLog.FirstDisplayedScrollingRowIndex = 0; } catch (InvalidOperationException) { }
            }
        }

        /// <summary>Undo: removes the selected check-in from the log (or the last one if none is selected).</summary>
        private void UndoCheckIn_Click(object sender, EventArgs e)
        {
            DataGridViewRow row = gridLog.SelectedRows.Count > 0 ? gridLog.SelectedRows[0] : (gridLog.Rows.Count > 0 ? gridLog.Rows[0] : null);
            var entry = row != null ? row.Tag as Pages.DataStore.CheckInEntry : null;
            if (row == null || entry == null)
            {
                SystemSounds.Beep.Play();
                return;
            }

            string text = entry.MemberName + " (" + entry.MemberId + ") at " + entry.When.ToString("HH:mm:ss") +
                          " - " + (entry.Granted ? "Granted" : "Denied");
            var answer = MessageBox.Show(this,
                "Undo this check-in?\n\n" + text + "\n\nIt will be removed from the audit log and the people-inside count will be corrected.",
                "Undo check-in", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;

            if (!Pages.DataStore.VoidCheckIn(entry.Id))
            {
                MessageBox.Show(this, "The check-in could not be undone in the database. Please try again.",
                    "Undo check-in", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            gridLog.Rows.Remove(row);
            gridLog.ClearSelection();
            RecalcCapacity();

            // if the result cards still show this person, clear them
            if (grantedCard.Current != null && grantedCard.Current.Id == entry.MemberId) grantedCard.ShowEmpty();
            if (deniedCard.Current != null && deniedCard.Current.Id == entry.MemberId) deniedCard.ShowEmpty();
            txtCheckIn.Focus();
        }

        // Draws the Granted / Denied chip in the ENTRY column.
        private void gridLog_CellPainting(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != colEntry.Index) return;

            e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
            string text = Convert.ToString(e.Value);
            bool ok = text == "Granted";
            var r = new Rectangle(e.CellBounds.Left + 4, e.CellBounds.Top + (e.CellBounds.Height - 22) / 2, 64, 22);

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.RoundRect(r, 11))
            using (var b = new SolidBrush(ok ? Theme.GreenPill : Theme.RedPill))
                e.Graphics.FillPath(b, path);
            TextRenderer.DrawText(e.Graphics, text, _chipFont, r, ok ? Theme.Green : Theme.Red,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            e.Handled = true;
        }

        // The fake gate traffic was removed: the log and the live count now show only real check-ins.
        private void simTimer_Tick(object sender, EventArgs e)
        {
        }

        // ---------- card buttons ----------

        private void ShowProfile(Member m)
        {
            if (m == null) return;
            MessageBox.Show(this,
                "Name:    " + m.Name + "\nID:         " + m.Id + "\nPhone:  " + m.Phone +
                "\nPlan:     " + m.Plan + "\nValid until: " + m.ValidUntil.ToString("MMM d, yyyy") +
                "\nStatus:  " + (m.IsActive ? "Active" : "Expired"),
                "Member profile", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void RenewPlan_Click(object sender, EventArgs e)
        {
            Member m = deniedCard.Current;
            if (m == null) return;

            // Same payment dialog as the Billing page: pick the plan and payment method.
            // The payment is recorded in Billing and the new date is written back to the member (see PageDataChanged).
            SyncMembersToPages();
            Pages.MemberRecord rec = Pages.PageData.Members.FirstOrDefault(x => x.Id == m.Id);
            if (rec == null) return;
            using (var dialog = new Pages.RenewDialog(rec))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
            }

            RefreshMatches();
            deniedCard.ShowEmpty();
            txtCheckIn.Text = m.Id; // ready to check them in again
            txtCheckIn.Focus();
        }

        private void ManagerOverride_Click(object sender, EventArgs e)
        {
            Member m = deniedCard.Current;
            if (m == null) return;
            var r = MessageBox.Show(this, "Manager override: let " + m.Name + " in with an expired plan?\nThis will be recorded in the audit log.",
                "Manager override", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;

            DateTime now = DateTime.Now;
            RecordCheckIn(now, m, true, "Manager override");
            _occupancy = Math.Min(Capacity, _occupancy + 1);
            UpdateCapacity();
            grantedCard.ShowMember(m, now);
            grantedCard.Emphasize(true);
            deniedCard.Emphasize(false);
            SetGate(true);
        }

        // ---------- header / sidebar ----------

        private void txtHeaderSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            txtCheckIn.Text = txtHeaderSearch.Text.Trim();
            txtCheckIn.Focus();
            txtCheckIn.SelectionStart = txtCheckIn.TextLength;
        }

        private void btnBell_Click(object sender, EventArgs e)
        {
            MessageBox.Show(this, "2 plans expire in the next 7 days.\n1 manager override was logged today.",
                "Notifications", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void NavButton_Click(object sender, EventArgs e)
        {
            var b = (Button)sender;
            if (b == navCheckIn) { ShowCheckInScreen(); return; }
            if (b == navMembers) { ShowPage(navMembers, () => new Pages.MembersPage()); return; }
            if (b == navBilling) { ShowPage(navBilling, () => new Pages.BillingPage()); return; }
            if (b == navPlans) { ShowPage(navPlans, () => new Pages.PlansPage()); return; }
            if (b == navTrainers) { ShowPage(navTrainers, () => new Pages.TrainersPage()); return; }

            // any other button
            MessageBox.Show(this, b.Text + " is planned for the next iteration.", "FitDesk Central",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------- Members and Billing pages ----------

        /// <summary>Shows a page in the content area (right of the sidebar) in place of the check-in screen.</summary>
        private void ShowPage(Button nav, Func<Control> createPage)
        {
            RemovePage();
            SyncMembersToPages(); // the page opens with the same people, plans and dates as this screen

            _page = createPage();
            _page.Dock = DockStyle.Fill;
            headerPanel.Visible = false;
            bodyPanel.Visible = false;
            contentPanel.Controls.Add(_page);
            _page.BringToFront();
            SetActiveNav(nav);
        }

        /// <summary>Goes back to the check-in screen and refreshes what a renewal may have changed.</summary>
        private void ShowCheckInScreen()
        {
            if (_page == null) return; // already on the check-in screen

            RemovePage();
            headerPanel.Visible = true;
            bodyPanel.Visible = true;
            SetActiveNav(navCheckIn);

            RefreshMatches();
            if (deniedCard.Current != null && deniedCard.Current.IsActive)
            {
                deniedCard.ShowEmpty(); // that member was renewed, so the red card no longer applies
            }
            txtCheckIn.Focus();
        }

        private void RemovePage()
        {
            if (_page == null) return;
            contentPanel.Controls.Remove(_page);
            _page.Dispose(); // the page stops listening for data changes
            _page = null;
        }

        private void SetActiveNav(Button active)
        {
            StyleNav(navCheckIn, active == navCheckIn);
            StyleNav(navMembers, active == navMembers);
            StyleNav(navBilling, active == navBilling);
            StyleNav(navPlans, active == navPlans);
            StyleNav(navTrainers, active == navTrainers);
        }

        /// <summary>Check-in data to the pages.</summary>
        private void SyncMembersToPages()
        {
            Pages.PageData.LoadMembers(_members.Select(m => new Pages.MemberRecord
            {
                Id = m.Id,
                Name = m.Name,
                Phone = m.Phone,
                Plan = m.Plan,
                Email = "",
                ValidUntil = m.ValidUntil
            }).ToList());
        }

        /// <summary>The pages to the check-in data (runs after every renewal, edit or new member on a page).</summary>
        private void PageDataChanged(object sender, EventArgs e)
        {
            foreach (Pages.MemberRecord rec in Pages.PageData.Members)
            {
                Member m = _members.FirstOrDefault(x => x.Id == rec.Id);
                if (m == null)
                {
                    // a member added on the Members page joins the Check-in data too
                    _members.Add(new Member { Id = rec.Id, Name = rec.Name, Phone = rec.Phone, Plan = rec.Plan, ValidUntil = rec.ValidUntil });
                    continue;
                }
                m.Name = rec.Name;
                m.Phone = rec.Phone;
                m.Plan = rec.Plan;
                m.ValidUntil = rec.ValidUntil;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Pages.PageData.Changed -= PageDataChanged;
            base.OnFormClosed(e);
        }

        private void linkSignOut_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            SignedOut = true;
            Close();
        }
    }
}