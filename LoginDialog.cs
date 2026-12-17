using System;
using System.Drawing;
using System.Windows.Forms;

internal static class LoginDialog
{
    internal static bool Configure(Form owner, TickOptions account)
    {
        using (var dialog = new Form {
            Text = "TickTick のアプリ登録", StartPosition = FormStartPosition.CenterParent,
            Font = owner.Font, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
        })
        {
            var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoSize = true, Padding = new Padding(16) };
            var link = new LinkLabel { Text = "1. TickTick Developer Center でアプリを登録 ↗", AutoSize = true };
            link.LinkClicked += (s,e) => {
                try { OAuth.Browse("https://developer.ticktick.com/manage"); }
                catch (Exception) { MessageBox.Show(dialog, "https://developer.ticktick.com/manage を開いてください。"); }
            };
            var id = new TextBox { Width = 380, Text = account.ClientId, AccessibleName = "Client ID" };
            var secret = new TextBox { Width = 380, Text = account.ClientSecret,
                UseSystemPasswordChar = true, AccessibleName = "Client Secret" };
            var ok = new Button { Text = "ブラウザで認可へ", AutoSize = true, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "キャンセル", AutoSize = true, DialogResult = DialogResult.Cancel };
            var actions = new FlowLayoutPanel { AutoSize = true };
            actions.Controls.AddRange(new Control[] { cancel, ok });
            panel.Controls.AddRange(new Control[] {
                link, new Label { Text = "2. Redirect URL に下のアドレスを登録", AutoSize = true },
                new TextBox { Text = OAuth.Redirect, ReadOnly = true, Width = 380 },
                new Label { Text = "3. Client ID", AutoSize = true }, id,
                new Label { Text = "Client Secret", AutoSize = true }, secret, actions
            });
            dialog.Controls.Add(panel);
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;
            EventHandler validate = (s,e) => ok.Enabled = id.Text.Trim() != "" && secret.Text.Trim() != "";
            id.TextChanged += validate;
            secret.TextChanged += validate;
            validate(null, EventArgs.Empty);
            if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
            account.ClientId = id.Text.Trim();
            account.ClientSecret = secret.Text.Trim();
            return true;
        }
    }
}
