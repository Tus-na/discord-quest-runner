using System;
using System.Drawing;
using System.Windows.Forms;

class Program {
    static void Main(string[] args) {
        int m;
        int mins = (args.Length > 0 && int.TryParse(args[0], out m) && m > 0) ? m : 15;
        int s = mins * 60;

        var f = new Form {
            Text = "Quest Timer",
            Size = new Size(220, 110),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedToolWindow,
            TopMost = true
        };
        var l = new Label {
            Text = string.Format("{0:D2}:00", mins),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 22, FontStyle.Bold)
        };
        var t = new Timer { Interval = 1000 };
        t.Tick += (o, e) => {
            s--;
            l.Text = string.Format("{0:D2}:{1:D2}", s / 60, s % 60);
            if (s <= 0) {
                t.Stop();
                f.Close();
            }
        };
        f.Controls.Add(l);
        t.Start();
        Application.Run(f);
    }
}
