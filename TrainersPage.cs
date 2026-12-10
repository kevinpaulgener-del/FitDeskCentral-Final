// FitDesk Central - front desk "Trainers" tab: the trainer list, trainer ID cards, and adding or deleting trainer accounts.
// It works like the Members tab. Only the front desk window opens this page, so only front desk staff can
// add or delete trainers and change the photo on a trainer's ID.

#nullable disable

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using FitDeskCentral.Portal;
using FitDeskCentral.Training;

namespace FitDeskCentral.Pages
{
    internal sealed class TrainersPage : UserControl
    {
        private static readonly string[] DayNames = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

        private readonly TextBox _search;
        private readonly ListView _list;
        private readonly Label _count;

        private readonly CardPanel _detail;
        private readonly AvatarBox _avatar;
        private readonly Label _name, _idLine, _empty;
        private readonly Label[] _caps = new Label[6];
        private readonly Label[] _vals = new Label[6];
        private readonly Button _delete, _photo, _viewId, _edit;
        private TrainerRecord _selected;

        public TrainersPage()
        {
            Dock = DockStyle.Fill;
            BackColor = PageStyle.Page;
            DoubleBuffered = true;
            Padding = new Padding(PageStyle.S(32), PageStyle.S(28), PageStyle.S(32), PageStyle.S(24));

            // ---- list card
            var listCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1) };

            _list = new ListView { Dock = DockStyle.Fill };
            _list.Columns.Add("Name", PageStyle.S(190));
            _list.Columns.Add("ID", PageStyle.S(100));
            _list.Columns.Add("Specialty", PageStyle.S(200));
            _list.Columns.Add("Fee", PageStyle.S(110));
            _list.Columns.Add("Days", PageStyle.S(200));
            _list.Columns.Add("Hours", PageStyle.S(120));
            ListStyler.Apply(_list, -1);
            ListStyler.Stretch(_list, 2);
            _list.SelectedIndexChanged += delegate
            {
                ShowTrainer(_list.SelectedItems.Count > 0 ? (TrainerRecord)_list.SelectedItems[0].Tag : null);
            };

            _count = PageStyle.MakeLabel("", PageStyle.Body(12), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _count.Dock = DockStyle.Bottom;
            _count.Height = PageStyle.S(36);
            _count.Padding = new Padding(PageStyle.S(16), 0, 0, 0);

            var bar = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(88), BackColor = Color.White };
            Label searchCaption = PageStyle.MakeLabel("Search by name, ID, specialty or email", PageStyle.BodyStrong(12),
                PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _search = new TextBox { Font = PageStyle.Body(15), BorderStyle = BorderStyle.FixedSingle };
            bar.Controls.Add(searchCaption);
            bar.Controls.Add(_search);
            Action layoutBar = delegate
            {
                int pad = PageStyle.S(16);
                searchCaption.SetBounds(pad, PageStyle.S(10), bar.ClientSize.Width - pad * 2, PageStyle.S(22));
                _search.Location = new Point(pad, PageStyle.S(38));
                _search.Width = Math.Max(PageStyle.S(120), bar.ClientSize.Width - pad * 2);
            };
            bar.Resize += delegate { layoutBar(); };
            layoutBar();
            _search.TextChanged += delegate { Refill(); };

            listCard.Controls.Add(_list);   // Fill first,
            listCard.Controls.Add(_count);  // then Bottom,
            listCard.Controls.Add(bar);     // then Top

            // ---- detail card
            _detail = new CardPanel { Dock = DockStyle.Fill };
            _avatar = new AvatarBox();
            _name = PageStyle.MakeLabel("", PageStyle.Display(26), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            _idLine = PageStyle.MakeLabel("", PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
            _empty = PageStyle.MakeLabel("Select a trainer to see their details and ID card.", PageStyle.Body(14),
                PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            string[] captions = { "Email", "Specialty", "Fee per session", "Working days", "Hours", "Booked sessions" };
            for (int i = 0; i < captions.Length; i++)
            {
                _caps[i] = PageStyle.MakeLabel(captions[i], PageStyle.Body(14), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                _vals[i] = PageStyle.MakeLabel("", PageStyle.BodyStrong(14), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleRight);
                _detail.Controls.Add(_caps[i]);
                _detail.Controls.Add(_vals[i]);
            }
            _delete = PageStyle.MakeButton("Delete trainer", false);
            _delete.ForeColor = PageStyle.Danger;
            _delete.FlatAppearance.BorderColor = PageStyle.Danger;
            _delete.Click += delegate { DeleteSelected(); };
            _photo = PageStyle.MakeButton("Change ID photo", false);
            _photo.Click += delegate { ChangePhotoSelected(); };
            _viewId = PageStyle.MakeButton("View ID card", false);
            _viewId.Click += delegate { ViewIdSelected(); };
            _edit = PageStyle.MakeButton("Edit trainer", true);
            _edit.Click += delegate { EditSelected(); };
            _detail.Controls.Add(_avatar);
            _detail.Controls.Add(_name);
            _detail.Controls.Add(_idLine);
            _detail.Controls.Add(_empty);
            _detail.Controls.Add(_delete);
            _detail.Controls.Add(_photo);
            _detail.Controls.Add(_viewId);
            _detail.Controls.Add(_edit);
            _detail.Resize += delegate { LayoutDetail(); };

            var detailHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(390), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(24), 0, 0, 0) };
            detailHost.Controls.Add(_detail);

            var content = new Panel { Dock = DockStyle.Fill, BackColor = PageStyle.Page, Padding = new Padding(0, PageStyle.S(20), 0, 0) };
            content.Controls.Add(listCard);   // Fill first,
            content.Controls.Add(detailHost); // then Right

            // ---- header
            var header = new Panel { Dock = DockStyle.Top, Height = PageStyle.S(84), BackColor = PageStyle.Page };
            Label title = PageStyle.MakeLabel("TRAINERS", PageStyle.Display(36), PageStyle.TextPrimary, PageStyle.Page, ContentAlignment.MiddleLeft);
            title.Dock = DockStyle.Top;
            title.Height = PageStyle.S(52);
            Label sub = PageStyle.MakeLabel("See trainers and their ID cards, add or delete trainer accounts, change the photo on an ID",
                PageStyle.Body(14), PageStyle.TextMuted, PageStyle.Page, ContentAlignment.MiddleLeft);
            sub.Dock = DockStyle.Fill;
            Button add = PageStyle.MakeButton("+  Add trainer", true);
            add.Dock = DockStyle.Fill;
            add.Click += delegate { AddTrainer(); };
            var addHost = new Panel { Dock = DockStyle.Right, Width = PageStyle.S(190), BackColor = PageStyle.Page, Padding = new Padding(PageStyle.S(16), PageStyle.S(16), 0, PageStyle.S(16)) };
            addHost.Controls.Add(add);
            header.Controls.Add(sub);
            header.Controls.Add(title);
            header.Controls.Add(addHost);

            Controls.Add(content); // Fill first, then Top
            Controls.Add(header);

            TrainingData.Changed += OnDataChanged;
            Refill();
            ShowTrainer(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                TrainingData.Changed -= OnDataChanged;
            }
            base.Dispose(disposing);
        }

        private void OnDataChanged(object sender, EventArgs e)
        {
            Refill();
        }

        private static string DaysText(TrainerRecord t)
        {
            var days = new List<string>();
            for (int i = 0; i < 7; i++)
            {
                if (t.WorkDays[i]) { days.Add(DayNames[i]); }
            }
            return days.Count == 0 ? "-" : string.Join(" ", days);
        }

        private static string HoursText(TrainerRecord t)
        {
            return t.StartHour.ToString("00", CultureInfo.InvariantCulture) + ":00 - " + t.EndHour.ToString("00", CultureInfo.InvariantCulture) + ":00";
        }

        private void Refill()
        {
            string keepId = _selected != null ? _selected.Id : null;
            string q = _search.Text.Trim().ToLowerInvariant();
            int shown = 0;

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (TrainerRecord t in TrainingData.Trainers.OrderBy(x => x.Name))
            {
                if (q.Length > 0)
                {
                    bool hit = (t.Name ?? "").ToLowerInvariant().Contains(q) ||
                               (t.Id ?? "").ToLowerInvariant().Contains(q) ||
                               (t.Specialty ?? "").ToLowerInvariant().Contains(q) ||
                               (t.Email ?? "").ToLowerInvariant().Contains(q);
                    if (!hit) { continue; }
                }

                var item = new ListViewItem(t.Name) { Tag = t };
                item.SubItems.Add(t.Id);
                item.SubItems.Add(t.Specialty);
                item.SubItems.Add(PageStyle.Money(t.Fee));
                item.SubItems.Add(DaysText(t));
                item.SubItems.Add(HoursText(t));
                _list.Items.Add(item);
                if (t.Id == keepId) { item.Selected = true; }
                shown++;
            }
            _list.EndUpdate();

            _count.Text = shown + " of " + TrainingData.Trainers.Count + " trainers";
            if (_list.SelectedItems.Count == 0)
            {
                ShowTrainer(null);
            }
            else
            {
                ShowTrainer((TrainerRecord)_list.SelectedItems[0].Tag);   // show the latest details after an edit
            }
        }

        private void SelectTrainer(string id)
        {
            foreach (ListViewItem item in _list.Items)
            {
                if (((TrainerRecord)item.Tag).Id == id)
                {
                    item.Selected = true;
                    item.EnsureVisible();
                    return;
                }
            }
        }

        private void ShowTrainer(TrainerRecord t)
        {
            _selected = t;
            bool has = t != null;
            _avatar.Visible = has;
            _name.Visible = has;
            _idLine.Visible = has;
            _empty.Visible = !has;
            _delete.Enabled = has;
            _photo.Enabled = has;
            _viewId.Enabled = has;
            _edit.Enabled = has;
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].Visible = has;
                _vals[i].Visible = has;
            }
            if (!has) { return; }

            string[] words = (t.Name ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            _avatar.Initials = words.Length == 0 ? "?" : (words.Length == 1 ? words[0].Substring(0, 1) : words[0].Substring(0, 1) + words[1].Substring(0, 1)).ToUpperInvariant();
            _name.Text = t.Name;
            _idLine.Text = t.Id;

            _vals[0].Text = string.IsNullOrEmpty(t.Email) ? "-" : t.Email;
            _vals[1].Text = t.Specialty;
            _vals[2].Text = PageStyle.Money(t.Fee);
            _vals[3].Text = DaysText(t);
            _vals[4].Text = HoursText(t);
            _vals[5].Text = TrainingData.Bookings.Count(b => b.TrainerId == t.Id && b.Status == BookingStatus.Booked).ToString(CultureInfo.InvariantCulture);
            LayoutDetail();
        }

        private void LayoutDetail()
        {
            int pad = PageStyle.S(24);
            int w = _detail.ClientSize.Width - pad * 2;
            if (w <= 0) { return; }
            int y = pad;
            _empty.SetBounds(pad, pad, w, PageStyle.S(60));
            _avatar.SetBounds(pad, y, PageStyle.S(64), PageStyle.S(64));
            _name.SetBounds(pad + PageStyle.S(80), y + PageStyle.S(2), w - PageStyle.S(80), PageStyle.S(36));
            _idLine.SetBounds(pad + PageStyle.S(80), y + PageStyle.S(38), w - PageStyle.S(80), PageStyle.S(24));
            y += PageStyle.S(64) + PageStyle.S(22);
            int capW = PageStyle.S(140);
            for (int i = 0; i < _caps.Length; i++)
            {
                _caps[i].SetBounds(pad, y, capW, PageStyle.S(28));
                _vals[i].SetBounds(pad + capW, y, w - capW, PageStyle.S(28));
                y += PageStyle.S(40);
            }
            _edit.SetBounds(pad, _detail.ClientSize.Height - pad - PageStyle.S(48), w, PageStyle.S(48));
            _viewId.SetBounds(pad, _edit.Top - PageStyle.S(10) - PageStyle.S(44), w, PageStyle.S(44));
            _photo.SetBounds(pad, _viewId.Top - PageStyle.S(10) - PageStyle.S(44), w, PageStyle.S(44));
            _delete.SetBounds(pad, _photo.Top - PageStyle.S(22) - PageStyle.S(44), w, PageStyle.S(44));
        }

        // ------------------------------------------------------------ actions

        private void AddTrainer()
        {
            var start = new TrainerRecord { Id = TrainingData.NextTrainerId() };
            for (int i = 0; i < 5; i++) { start.WorkDays[i] = true; }   // Monday to Friday to begin with

            using (var dialog = new TrainerDialog(start, true))
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) { return; }

                TrainerRecord created = dialog.Result;
                string error = TrainingData.AddTrainer(created);
                if (error != null)
                {
                    MessageBox.Show(FindForm(), error, "Add trainer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SelectTrainer(created.Id);
                MessageBox.Show(FindForm(),
                    "Trainer account created.\n\nID: " + created.Id + "\nThey can sign in with the ID or the email.\n" +
                    "The starting password is trainer123. Tell them to change it with \"Forgot password\" using the verification code on the back of their ID (View ID card).\n\n" +
                    "You can also set their ID photo with Change ID photo.",
                    "Add trainer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void EditSelected()
        {
            if (_selected == null) { return; }
            using (var dialog = new TrainerDialog(_selected, false))
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) { return; }
                string error = TrainingData.UpdateTrainer(_selected, dialog.Result);
                if (error != null)
                {
                    MessageBox.Show(FindForm(), error, "Edit trainer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void DeleteSelected()
        {
            if (_selected == null) { return; }
            TrainerRecord t = _selected;

            string reason = TrainingData.WhyCannotDeleteTrainer(t);
            if (reason != null)
            {
                MessageBox.Show(FindForm(), reason, "Delete trainer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult answer = MessageBox.Show(FindForm(),
                "Delete the account of " + t.Name + " (" + t.Id + ")?\n\n" +
                "They will no longer be able to sign in, and members can no longer book them. " +
                "Their past sessions, payments and workouts are kept for the records.\n\nThis cannot be undone.",
                "Delete trainer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) { return; }

            TrainingData.DeleteTrainer(t);
        }

        private void ChangePhotoSelected()
        {
            if (_selected == null) { return; }
            if (IdPhotoPicker.Change(FindForm(), _selected.Id))
            {
                MessageBox.Show(FindForm(), "The photo on " + _selected.Name + "'s ID card was updated.", "ID photo",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ViewIdSelected()
        {
            if (_selected == null) { return; }
            using (var dialog = IdCardDialog.ForTrainer(_selected))
            {
                dialog.ShowDialog(FindForm());
            }
        }
    }

    /// <summary>Add or edit a trainer: name, specialty, email, fee per session, working days and hours.</summary>
    internal sealed class TrainerDialog : Form
    {
        private static readonly string[] DayNames = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

        private readonly TrainerRecord _existing;
        private readonly TextBox _name, _specialty, _email, _fee;
        private readonly CheckBox[] _days = new CheckBox[7];
        private readonly ComboBox _start, _end;
        private readonly Label _error;

        [System.ComponentModel.Browsable(false), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal TrainerRecord Result { get; private set; }

        public TrainerDialog(TrainerRecord existing, bool isNew)
        {
            _existing = existing;
            DialogKit.Prepare(this, isNew ? "Add trainer" : "Edit trainer");

            int pad = PageStyle.S(28), w = PageStyle.S(448), y = pad;
            DialogKit.Title(this, isNew ? "ADD TRAINER" : "EDIT TRAINER", pad, y, w);
            y += PageStyle.S(52);

            if (!isNew)
            {
                Label idLine = PageStyle.MakeLabel("ID  " + existing.Id + "  (the ID never changes)", PageStyle.Body(13), PageStyle.TextMuted, Color.White, ContentAlignment.MiddleLeft);
                idLine.SetBounds(pad, y - PageStyle.S(8), w, PageStyle.S(22));
                Controls.Add(idLine);
                y += PageStyle.S(20);
            }

            _name = AddField("Full name", existing.Name, pad, ref y, w);
            _specialty = AddField("Specialty (for example Boxing and cardio)", existing.Specialty, pad, ref y, w);
            _email = AddField("Email (the trainer can sign in with it)", existing.Email, pad, ref y, w);
            _fee = AddField("Fee per session (pesos)", existing.Fee > 0m ? existing.Fee.ToString("0.##", CultureInfo.CurrentCulture) : "", pad, ref y, w);

            Controls.Add(DialogKit.Caption("Working days", pad, y, w));
            y += PageStyle.S(24);
            int cw = w / 7;
            for (int i = 0; i < 7; i++)
            {
                _days[i] = new CheckBox
                {
                    Text = DayNames[i],
                    Checked = existing.WorkDays[i],
                    Font = PageStyle.Body(13),
                    AutoSize = false,
                    Bounds = new Rectangle(pad + i * cw, y, cw, PageStyle.S(28))
                };
                Controls.Add(_days[i]);
            }
            y += PageStyle.S(40);

            int half = (w - PageStyle.S(12)) / 2;
            Controls.Add(DialogKit.Caption("First hour", pad, y, half));
            Controls.Add(DialogKit.Caption("Last hour (sessions end by)", pad + half + PageStyle.S(12), y, half));
            y += PageStyle.S(24);
            _start = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(15), Location = new Point(pad, y), Width = half };
            _end = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = PageStyle.Body(15), Location = new Point(pad + half + PageStyle.S(12), y), Width = half };
            for (int h = 6; h <= 20; h++) { _start.Items.Add(h.ToString("00", CultureInfo.InvariantCulture) + ":00"); }
            for (int h = 7; h <= 21; h++) { _end.Items.Add(h.ToString("00", CultureInfo.InvariantCulture) + ":00"); }
            _start.SelectedIndex = Math.Max(0, Math.Min(14, existing.StartHour - 6));
            _end.SelectedIndex = Math.Max(0, Math.Min(14, existing.EndHour - 7));
            Controls.Add(_start);
            Controls.Add(_end);
            y += _start.Height + PageStyle.S(12);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.AutoEllipsis = false;
            _error.SetBounds(pad, y, w, PageStyle.S(40));
            Controls.Add(_error);
            y = _error.Bottom + PageStyle.S(6);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton(isNew ? "Create account" : "Save changes", true);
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
            Controls.Add(DialogKit.Caption(caption, x, y, w));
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
            y += box.PreferredHeight + PageStyle.S(12);
            return box;
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            decimal fee;
            if (!DialogKit.TryDecimal(_fee.Text.Trim(), out fee))
            {
                _error.Text = "Enter the fee as a number, for example 600.";
                _fee.Focus();
                return;
            }

            var rec = new TrainerRecord
            {
                Id = _existing.Id,
                Name = _name.Text.Trim(),
                Specialty = _specialty.Text.Trim(),
                Email = _email.Text.Trim(),
                Fee = fee,
                StartHour = 6 + _start.SelectedIndex,
                EndHour = 7 + _end.SelectedIndex
            };
            for (int i = 0; i < 7; i++) { rec.WorkDays[i] = _days[i].Checked; }

            string error = TrainingData.ValidateTrainer(rec);
            if (error != null)
            {
                _error.Text = error;
                return;
            }

            Result = rec;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
