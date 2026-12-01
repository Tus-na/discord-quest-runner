using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

class Program {
    static void Main(string[] args) {
        int mins = 15;
        bool headless = false;

        for (int i = 0; i < args.Length; i++) {
            string a = args[i].Trim();
            if (string.Equals(a, "--headless", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "-headless", StringComparison.OrdinalIgnoreCase)) {
                headless = true;
            } else {
                int m;
                if (int.TryParse(a, out m) && m > 0) {
                    mins = m;
                }
            }
        }

        if (headless) {
            // Run silently in the background without any UI window.
            long totalMs = (long)mins * 60L * 1000L;
            const int chunkMs = 1000;
            while (totalMs > 0) {
                int sleepMs = totalMs > chunkMs ? chunkMs : (int)totalMs;
                Thread.Sleep(sleepMs);
                totalMs -= sleepMs;
            }
            return;
        }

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
