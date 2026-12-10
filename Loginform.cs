using System;
using System.Drawing;
using System.Windows.Forms;

namespace FitDeskCentral
{
    public partial class LoginForm : Form
    {
        public LoginForm()
        {
            InitializeComponent();
            Theme.StyleButton(btnSignIn, true);
            btnSignIn.Font = new Font(Theme.BodyFont, 11F, FontStyle.Bold);
            BuildFeatureGrid();
            ApplyRole();
        }

        private void LoginForm_Load(object sender, EventArgs e)
        {
            LoginForm_Resize(sender, e);
            CenterCard();
            txtUser.Focus();
        }

        // Left (orange) half always takes ~50% of the window.
        private void LoginForm_Resize(object sender, EventArgs e)
        {
            leftPanel.Width = Math.Max(520, ClientSize.Width / 2);
        }

        private void rightPanel_Resize(object sender, EventArgs e)
        {
            CenterCard();
        }

        private void CenterCard()
        {
            loginCard.Left = Math.Max(0, (rightPanel.ClientSize.Width - loginCard.Width) / 2);
            loginCard.Top = Math.Max(0, (rightPanel.ClientSize.Height - loginCard.Height) / 2);
        }

        private void BuildFeatureGrid()
        {
            string[,] items =
            {
                { "Fast ID check-in", "Give your member ID at the front counter. Access is checked in real time." },
                { "Trainer calendar", "See open slots and book 1-on-1 sessions with no double bookings." },
                { "Workout log", "Track sessions, goals and attendance history with your trainer." },
                { "Billing and renewals", "Pay online and get a reminder before your plan expires." }
            };
            for (int i = 0; i < 4; i++)
            {
                var cell = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0, 0, 14, 6) };
                var title = new Label
                {
                    Text = items[i, 0],
                    Dock = DockStyle.Top,
                    Height = 22,
                    Font = new Font(Theme.BodyFont, 10F, FontStyle.Bold),
                    ForeColor = Theme.Ink
                };
                var desc = new Label
                {
                    Text = items[i, 1],
                    Dock = DockStyle.Fill,
                    Font = new Font(Theme.BodyFont, 9F),
                    ForeColor = ColorTranslator.FromHtml("#2B1204")
                };
                cell.Controls.Add(desc);
                cell.Controls.Add(title);
                featureGrid.Controls.Add(cell, i % 2, i / 2);
            }
        }

        private UserRole CurrentRole()
        {
            if (rbTrainer.Checked) return UserRole.Trainer;
            if (rbStaff.Checked) return UserRole.FrontDesk;
            return UserRole.Member;
        }

        private void rbRole_CheckedChanged(object sender, EventArgs e)
        {
            ApplyRole();
        }

        // Updates tab highlight, field label, placeholder and demo hint for the chosen role.
        private void ApplyRole()
        {
            foreach (var rb in new[] { rbMember, rbTrainer, rbStaff })
                rb.ForeColor = rb.Checked ? Theme.Ink : Theme.Muted;

            UserRole role = CurrentRole();
            switch (role)
            {
                case UserRole.Trainer:
                    lblUser.Text = "Trainer ID or email";
                    Theme.SetCue(txtUser, "TR-0001 or trainer@fitdesk.com");
                    break;
                case UserRole.FrontDesk:
                    lblUser.Text = "Staff ID or username";
                    Theme.SetCue(txtUser, "ST-0001 or lea.cruz");
                    break;
                default:
                    lblUser.Text = "Member ID or email";
                    Theme.SetCue(txtUser, "FD-004218 or you@example.com");
                    break;
            }
            Theme.SetCue(txtPass, "Password");
            lblDemo.Text = MockData.DemoHint(role);
            lblError.Text = "";
        }

        private void linkForgot_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            UserRole role = CurrentRole();
            if (role == UserRole.FrontDesk)
            {
                MessageBox.Show(this, "Staff passwords are reset by the manager.\nAsk the manager to reset your login.",
                    "Forgot password", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new Portal.ForgotPasswordDialog(role, txtUser.Text.Trim()))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    txtPass.Clear();
                    lblError.Text = "";
                    MessageBox.Show(this, "Your password was changed. Sign in with your new password.",
                        "Forgot password", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    txtPass.Focus();
                }
            }
        }

        private void btnSignIn_Click(object sender, EventArgs e)
        {
            UserRole role = CurrentRole();
            string user = txtUser.Text.Trim();
            string pass = txtPass.Text;

            if (user.Length == 0 || pass.Length == 0)
            {
                lblError.Text = "Enter your ID or email and your password.";
                return;
            }
            // Members and trainers sign in with their saved (hashed) password; front desk staff still use the demo login.
            string loginError = "Incorrect ID or password for this role.";
            bool valid;
            if (role == UserRole.FrontDesk)
            {
                valid = MockData.ValidateLogin(role, user, pass);
            }
            else
            {
                valid = AccountStore.Verify(role, user, pass, out loginError);
            }
            if (!valid)
            {
                lblError.Text = loginError;
                return;
            }
            lblError.Text = "";

            switch (role)
            {
                case UserRole.FrontDesk:
                    OpenCheckInControlCenter();
                    break;
                case UserRole.Trainer:
                    OpenTrainerPortal(user);
                    break;
                default:
                    OpenMemberPortal(user);
                    break;
            }
        }

        // Same pattern again for trainers: schedule calendar, clients and workout logs, earnings.
        private void OpenTrainerPortal(string loginName)
        {
            Training.TrainerRecord trainer = Training.TrainerDirectory.Find(loginName);
            if (trainer == null)
            {
                lblError.Text = "No trainer account was found for that ID or email.";
                return;
            }

            var f = new Training.TrainerPortalForm(trainer);
            f.FormClosed += (s, args) =>
            {
                if (f.SignedOut)
                {
                    txtPass.Clear();
                    Show();
                    txtPass.Focus();
                }
                else
                {
                    Close(); // closing the window exits the app
                }
            };
            Hide();
            f.Show();
        }

        // Same pattern as the Check-in Control Center: open the member's window, and come back here after "Sign out".
        private void OpenMemberPortal(string loginName)
        {
            Member member = Portal.MemberPortal.FindMember(loginName);
            if (member == null)
            {
                lblError.Text = "No member account was found for that ID or email.";
                return;
            }

            var f = new Portal.MemberPortalForm(member);
            f.FormClosed += (s, args) =>
            {
                if (f.SignedOut)
                {
                    txtPass.Clear();
                    Show();
                    txtPass.Focus();
                }
                else
                {
                    Close(); // closing the window exits the app
                }
            };
            Hide();
            f.Show();
        }

        private void OpenCheckInControlCenter()
        {
            var f = new CheckInForm();
            f.FormClosed += (s, args) =>
            {
                if (f.SignedOut)
                {
                    txtPass.Clear();
                    Show();
                    txtPass.Focus();
                }
                else
                {
                    Close(); // closing the window exits the app
                }
            };
            Hide();
            f.Show();
        }
    }
}