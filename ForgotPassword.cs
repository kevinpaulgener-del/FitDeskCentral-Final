// FitDesk Central - "Forgot password" for members and trainers.
// The person types their ID, the verification code printed on the back of their ID card, and a new password.

#nullable disable

using System;
using System.Drawing;
using System.Windows.Forms;
using FitDeskCentral.Pages;

namespace FitDeskCentral.Portal
{
    internal sealed class ForgotPasswordDialog : Form
    {
        private readonly UserRole _role;
        private readonly TextBox _id, _code, _new, _confirm;
        private readonly Label _error;

        public ForgotPasswordDialog(UserRole role, string idSoFar)
        {
            _role = role;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Forgot password";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.White;

            int pad = PageStyle.S(28), w = PageStyle.S(400), y = pad;

            Label title = PageStyle.MakeLabel("RESET PASSWORD", PageStyle.Display(28), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            title.SetBounds(pad, y, w, PageStyle.S(44));
            Controls.Add(title);
            y = title.Bottom + PageStyle.S(4);

            Label help = PageStyle.MakeLabel(
                "Type your ID and the verification code on the back of your ID card (code looks like " + (role == UserRole.Trainer ? "TR" : "FD") + "-12345-AB-678). Then choose a new password.",
                PageStyle.Body(13), PageStyle.TextMuted, Color.White, ContentAlignment.TopLeft);
            help.AutoEllipsis = false;
            help.SetBounds(pad, y, w, PageStyle.S(60));
            Controls.Add(help);
            y = help.Bottom + PageStyle.S(8);

            _id = AddField(role == UserRole.Trainer ? "Trainer ID or email" : "Member ID or email", idSoFar, false, pad, ref y, w);
            _code = AddField("Verification code (back of your ID)", "", false, pad, ref y, w);
            _new = AddField("New password (at least " + AccountStore.MinPasswordLength + " characters)", "", true, pad, ref y, w);
            _confirm = AddField("Confirm new password", "", true, pad, ref y, w);

            _error = PageStyle.MakeLabel("", PageStyle.BodyStrong(12), PageStyle.Danger, Color.White, ContentAlignment.MiddleLeft);
            _error.AutoEllipsis = false;
            _error.SetBounds(pad, y, w, PageStyle.S(40));
            Controls.Add(_error);
            y = _error.Bottom + PageStyle.S(8);

            Button cancel = PageStyle.MakeButton("Cancel", false);
            cancel.DialogResult = DialogResult.Cancel;
            Button save = PageStyle.MakeButton("Reset password", true);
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

        private TextBox AddField(string caption, string value, bool password, int x, ref int y, int w)
        {
            Label l = PageStyle.MakeLabel(caption, PageStyle.BodyStrong(13), PageStyle.TextPrimary, Color.White, ContentAlignment.MiddleLeft);
            l.SetBounds(x, y, w, PageStyle.S(22));
            Controls.Add(l);
            y += PageStyle.S(24);
            var box = new TextBox
            {
                Text = value ?? "",
                Font = PageStyle.Body(15),
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = password,
                Location = new Point(x, y),
                Width = w
            };
            Controls.Add(box);
            y += box.PreferredHeight + PageStyle.S(14);
            return box;
        }

        private void SaveClicked(object sender, EventArgs e)
        {
            if (_id.Text.Trim().Length == 0 || _code.Text.Trim().Length == 0)
            {
                _error.Text = "Enter your ID and the verification code.";
                return;
            }
            if (_new.Text != _confirm.Text)
            {
                _error.Text = "The two new passwords are not the same.";
                _confirm.Focus();
                return;
            }

            string error;
            if (!AccountStore.ResetPassword(_role, _id.Text, _code.Text, _new.Text, out error))
            {
                _error.Text = error;
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
