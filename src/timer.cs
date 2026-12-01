using System;
using System.Drawing;
using System.Windows.Forms;

class HiddenForm : Form {
    protected override bool ShowWithoutActivation {
        get { return true; }
    }
}

class Program {
    static void Main(string[] args) {
        int mins = 20;
        bool headless = false;
        bool minimized = false;

        for (int i = 0; i < args.Length; i++) {
            string a = args[i].Trim();
            if (string.Equals(a, "--headless", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "-headless", StringComparison.OrdinalIgnoreCase)) {
                headless = true;
            } else if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(a, "-minimized", StringComparison.OrdinalIgnoreCase)) {
                minimized = true;
            } else {
                int m;
                if (int.TryParse(a, out m) && m > 0) {
                    mins = m;
                }
            }
        }

        int s = mins * 60;

        Form f = headless ? (Form)new HiddenForm() : new Form();
        f.Text = "Quest Timer";

        Label l = null;
        if (headless) {
            // Keep a real Win32 top-level window + message loop so Discord detects the process,
            // while remaining invisible and non-focus-stealing.
            f.FormBorderStyle = FormBorderStyle.None;
            f.ShowInTaskbar = true;
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-32000, -32000);
            f.Size = new Size(1, 1);
            f.Opacity = 0;
        } else {
            f.Size = new Size(220, 110);
            f.StartPosition = FormStartPosition.CenterScreen;
            f.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            f.TopMost = !minimized;
            if (minimized) {
                f.WindowState = FormWindowState.Minimized;
            }

            l = new Label {
                Text = string.Format("{0:D2}:00", mins),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 22, FontStyle.Bold)
            };
            f.Controls.Add(l);
        }

        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (o, e) => {
            s--;
            if (l != null) {
                l.Text = string.Format("{0:D2}:{1:D2}", s / 60, s % 60);
            }
            if (s <= 0) {
                t.Stop();
                f.Close();
            }
        };
        t.Start();
        Application.Run(f);
    }
}
