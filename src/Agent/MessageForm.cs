using System.Drawing;
using System.Windows.Forms;

namespace ClassroomControl.Agent;

// Öğretmenden gelen mesajı gösteren küçük pencere.
public sealed class MessageForm : Form
{
    public MessageForm(string text)
    {
        Text = "Öğretmenden mesaj";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        ClientSize = new Size(420, 200);
        BackColor = Color.White;

        var body = new Label
        {
            Text = text,
            Font = new Font("Segoe UI", 13),
            ForeColor = Color.FromArgb(17, 24, 39),
            Location = new Point(24, 24),
            Size = new Size(372, 110),
            AutoEllipsis = true
        };

        var ok = new Button
        {
            Text = "Tamam",
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            Size = new Size(120, 40),
            Location = new Point(276, 144),
            DialogResult = DialogResult.OK
        };
        ok.Click += (_, _) => Close();

        Controls.Add(body);
        Controls.Add(ok);
        AcceptButton = ok;
    }
}
