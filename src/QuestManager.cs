using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DiscordQuestRunner {
    class ExeOption {
        public string RelativePath;
        public bool IsLauncher;

        public override string ToString() {
            return RelativePath + (IsLauncher ? " [launcher]" : " [game]");
        }
    }

    class GameEntry {
        public string Id;
        public string Name;
        public string NameLower;
        public string Acronym;
        public List<ExeOption> Executables;

        public override string ToString() {
            return Name;
        }
    }

    class RunningQuest {
        public string GameName;
        public string ExeName;
        public int Pid;
        public string RunDir;
        public Process Proc;
        public DateTime EndTimeUtc;
        public bool CleanedUp;
        public ListViewItem Row;
    }

    public class QuestManagerForm : Form {
        private const string ApiUrl = "https://discord.com/api/v9/applications/detectable";
        private const int CacheMaxHours = 6;

        private readonly string _repoRoot;
        private readonly string _workRoot;
        private readonly string _gamesRoot;
        private readonly string _cacheFile;
        private readonly string _localGamesFile;
        private readonly string _timerSource;
        private readonly string _baseTimerExe;

        private List<GameEntry> _allGames = new List<GameEntry>();
        private readonly List<RunningQuest> _runningQuests = new List<RunningQuest>();

        private TextBox _txtSearch;
        private ListBox _lstGames;
        private ComboBox _cmbExe;
        private NumericUpDown _numMinutes;
        private Button _btnStart;
        private Button _btnRefresh;
        private Button _btnOpenDiscord;
        private Button _btnEndTask;
        private Button _btnEndAll;
        private Button _btnCleanGames;
        private ListView _lvRunning;
        private Label _lblStatus;

        private System.Windows.Forms.Timer _searchDebounceTimer;
        private System.Windows.Forms.Timer _tickTimer;

        public QuestManagerForm() {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            if (File.Exists(Path.Combine(exeDir, "src\\timer.cs"))) {
                _repoRoot = exeDir;
            } else {
                DirectoryInfo parent = Directory.GetParent(exeDir);
                _repoRoot = parent != null ? parent.FullName : exeDir;
            }

            _workRoot = Path.Combine(Path.GetTempPath(), "discord-quest-runner");
            _gamesRoot = Path.Combine(_workRoot, "Games");
            _cacheFile = Path.Combine(_workRoot, "detectable.json");
            _localGamesFile = Path.Combine(_repoRoot, "games.json");
            _timerSource = Path.Combine(_repoRoot, "src\\timer.cs");
            _baseTimerExe = Path.Combine(_workRoot, "base_timer.exe");

            InitializeUi();
            InitializeTimers();
        }

        private void InitializeUi() {
            Text = "Discord Quest Manager";
            Size = new Size(820, 620);
            MinimumSize = new Size(720, 520);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);

            // Top bar
            Panel topPanel = new Panel();
            topPanel.Dock = DockStyle.Top;
            topPanel.Height = 46;
            topPanel.Padding = new Padding(10, 8, 10, 6);

            _lblStatus = new Label();
            _lblStatus.Text = "Initializing...";
            _lblStatus.AutoSize = false;
            _lblStatus.Dock = DockStyle.Fill;
            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatus.ForeColor = Color.DimGray;

            _btnOpenDiscord = new Button();
            _btnOpenDiscord.Text = "Open Discord / Quests";
            _btnOpenDiscord.Width = 155;
            _btnOpenDiscord.Dock = DockStyle.Right;
            _btnOpenDiscord.Click += delegate { OpenDiscordQuests(); };

            _btnRefresh = new Button();
            _btnRefresh.Text = "Refresh Games";
            _btnRefresh.Width = 115;
            _btnRefresh.Dock = DockStyle.Right;
            _btnRefresh.Click += delegate { LoadGamesAsync(true); };

            topPanel.Controls.Add(_lblStatus);
            topPanel.Controls.Add(_btnRefresh);
            topPanel.Controls.Add(_btnOpenDiscord);

            // Search & Launch panel
            GroupBox grpAdd = new GroupBox();
            grpAdd.Text = "Add & Run Quest (Background Mode)";
            grpAdd.Dock = DockStyle.Top;
            grpAdd.Height = 245;
            grpAdd.Padding = new Padding(10);

            Label lblSearch = new Label();
            lblSearch.Text = "Search game (name or acronym e.g. lol, hsr, zzz):";
            lblSearch.Location = new Point(12, 22);
            lblSearch.AutoSize = true;

            _txtSearch = new TextBox();
            _txtSearch.Location = new Point(12, 43);
            _txtSearch.Width = 430;
            _txtSearch.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtSearch.TextChanged += delegate {
                _searchDebounceTimer.Stop();
                _searchDebounceTimer.Start();
            };
            _txtSearch.KeyDown += TxtSearch_KeyDown;

            _lstGames = new ListBox();
            _lstGames.Location = new Point(12, 72);
            _lstGames.Size = new Size(430, 158);
            _lstGames.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lstGames.SelectedIndexChanged += delegate { UpdateSelectedGameExeOptions(); };
            _lstGames.DoubleClick += delegate { StartSelectedQuest(); };

            Label lblExe = new Label();
            lblExe.Text = "Executable:";
            lblExe.Location = new Point(460, 22);
            lblExe.AutoSize = true;
            lblExe.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _cmbExe = new ComboBox();
            _cmbExe.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbExe.Location = new Point(460, 43);
            _cmbExe.Width = 320;
            _cmbExe.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            Label lblMin = new Label();
            lblMin.Text = "Duration (minutes):";
            lblMin.Location = new Point(460, 82);
            lblMin.AutoSize = true;
            lblMin.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _numMinutes = new NumericUpDown();
            _numMinutes.Location = new Point(460, 103);
            _numMinutes.Width = 110;
            _numMinutes.Minimum = 1;
            _numMinutes.Maximum = 1440;
            _numMinutes.Value = 20;
            _numMinutes.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            _btnStart = new Button();
            _btnStart.Text = "Start Quest (Background)";
            _btnStart.Location = new Point(460, 145);
            _btnStart.Size = new Size(320, 38);
            _btnStart.BackColor = Color.FromArgb(88, 101, 242);
            _btnStart.ForeColor = Color.White;
            _btnStart.FlatStyle = FlatStyle.Flat;
            _btnStart.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            _btnStart.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _btnStart.Click += delegate { StartSelectedQuest(); };

            Label lblHint = new Label();
            lblHint.Text = "Tip: Accept the quest in Discord first. Timer runs silently\nin the background with no popup window.";
            lblHint.Location = new Point(460, 192);
            lblHint.Size = new Size(320, 40);
            lblHint.ForeColor = Color.DimGray;
            lblHint.Font = new Font("Segoe UI", 8.5f);
            lblHint.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            grpAdd.Controls.Add(lblSearch);
            grpAdd.Controls.Add(_txtSearch);
            grpAdd.Controls.Add(_lstGames);
            grpAdd.Controls.Add(lblExe);
            grpAdd.Controls.Add(_cmbExe);
            grpAdd.Controls.Add(lblMin);
            grpAdd.Controls.Add(_numMinutes);
            grpAdd.Controls.Add(_btnStart);
            grpAdd.Controls.Add(lblHint);

            // Running quests panel
            GroupBox grpRunning = new GroupBox();
            grpRunning.Text = "Running Quest Processes";
            grpRunning.Dock = DockStyle.Fill;
            grpRunning.Padding = new Padding(10);

            _lvRunning = new ListView();
            _lvRunning.Dock = DockStyle.Fill;
            _lvRunning.View = View.Details;
            _lvRunning.FullRowSelect = true;
            _lvRunning.GridLines = true;
            _lvRunning.MultiSelect = true;
            _lvRunning.Columns.Add("Game", 220);
            _lvRunning.Columns.Add("Executable", 230);
            _lvRunning.Columns.Add("PID", 75);
            _lvRunning.Columns.Add("Remaining", 95);
            _lvRunning.Columns.Add("Status", 120);

            Panel actionBar = new Panel();
            actionBar.Dock = DockStyle.Bottom;
            actionBar.Height = 42;
            actionBar.Padding = new Padding(0, 8, 0, 0);

            _btnEndTask = new Button();
            _btnEndTask.Text = "End Task";
            _btnEndTask.Width = 110;
            _btnEndTask.Dock = DockStyle.Left;
            _btnEndTask.BackColor = Color.FromArgb(218, 55, 60);
            _btnEndTask.ForeColor = Color.White;
            _btnEndTask.FlatStyle = FlatStyle.Flat;
            _btnEndTask.Click += delegate { EndSelectedTasks(); };

            _btnEndAll = new Button();
            _btnEndAll.Text = "End All";
            _btnEndAll.Width = 95;
            _btnEndAll.Dock = DockStyle.Left;
            _btnEndAll.Click += delegate { EndAllTasks(); };

            _btnCleanGames = new Button();
            _btnCleanGames.Text = "Clean Games";
            _btnCleanGames.Width = 115;
            _btnCleanGames.Dock = DockStyle.Right;
            _btnCleanGames.Click += delegate { CleanGamesFolder(); };

            actionBar.Controls.Add(_btnEndAll);
            actionBar.Controls.Add(_btnEndTask);
            actionBar.Controls.Add(_btnCleanGames);

            grpRunning.Controls.Add(_lvRunning);
            grpRunning.Controls.Add(actionBar);

            Controls.Add(grpRunning);
            Controls.Add(grpAdd);
            Controls.Add(topPanel);
            ActiveControl = _txtSearch;

            Load += delegate {
                EnsureDirectory(_workRoot);
                AutoLaunchDiscordAsync();
                LoadGamesAsync(false);
            };
            Shown += delegate {
                _txtSearch.Focus();
            };
            FormClosing += QuestManagerForm_FormClosing;
        }

        private void InitializeTimers() {
            _searchDebounceTimer = new System.Windows.Forms.Timer();
            _searchDebounceTimer.Interval = 90;
            _searchDebounceTimer.Tick += delegate {
                _searchDebounceTimer.Stop();
                PerformSearch(_txtSearch.Text);
            };

            _tickTimer = new System.Windows.Forms.Timer();
            _tickTimer.Interval = 1000;
            _tickTimer.Tick += delegate { UpdateRunningQuests(); };
            _tickTimer.Start();
        }

        private void TxtSearch_KeyDown(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Down && _lstGames.Items.Count > 0) {
                int next = _lstGames.SelectedIndex + 1;
                if (next < _lstGames.Items.Count) {
                    _lstGames.SelectedIndex = next;
                }
                e.Handled = true;
            } else if (e.KeyCode == Keys.Up && _lstGames.Items.Count > 0) {
                int prev = _lstGames.SelectedIndex - 1;
                if (prev >= 0) {
                    _lstGames.SelectedIndex = prev;
                }
                e.Handled = true;
            } else if (e.KeyCode == Keys.Enter) {
                StartSelectedQuest();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void SetStatus(string text) {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) {
                BeginInvoke(new Action(delegate { _lblStatus.Text = text; }));
            } else {
                _lblStatus.Text = text;
            }
        }

        private void AutoLaunchDiscordAsync() {
            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    if (Process.GetProcessesByName("Discord").Length == 0) {
                        LaunchDiscordClient(false);
                    }
                } catch {
                }
            });
        }

        private void OpenDiscordQuests() {
            try {
                if (Process.GetProcessesByName("Discord").Length == 0) {
                    LaunchDiscordClient(true);
                } else {
                    Process.Start(new ProcessStartInfo("discord://-/quests") { UseShellExecute = true });
                }
            } catch (Exception ex) {
                MessageBox.Show("Could not open Discord: " + ex.Message, "Discord Quest Manager",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void LaunchDiscordClient(bool openQuestsUri) {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string updateExe = Path.Combine(localAppData, "Discord\\Update.exe");
            if (File.Exists(updateExe)) {
                Process.Start(new ProcessStartInfo(updateExe, "--processStart Discord.exe") {
                    UseShellExecute = false
                });
                if (openQuestsUri) {
                    Thread.Sleep(2500);
                    Process.Start(new ProcessStartInfo("discord://-/quests") { UseShellExecute = true });
                }
            } else {
                Process.Start(new ProcessStartInfo("discord://-/quests") { UseShellExecute = true });
            }
        }

        private void LoadGamesAsync(bool forceRefresh) {
            _btnRefresh.Enabled = false;
            SetStatus(forceRefresh ? "Refreshing game list from Discord API..." : "Loading game database...");

            ThreadPool.QueueUserWorkItem(delegate {
                try {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
                    string rawDetectable = null;

                    bool useCache = false;
                    if (!forceRefresh && File.Exists(_cacheFile)) {
                        TimeSpan age = DateTime.UtcNow - File.GetLastWriteTimeUtc(_cacheFile);
                        if (age.TotalHours < CacheMaxHours) {
                            useCache = true;
                        }
                    }

                    if (useCache) {
                        rawDetectable = File.ReadAllText(_cacheFile, Encoding.UTF8);
                    } else {
                        try {
                            using (WebClient wc = new WebClient()) {
                                wc.Encoding = Encoding.UTF8;
                                wc.Headers.Add("User-Agent", "Mozilla/5.0");
                                rawDetectable = wc.DownloadString(ApiUrl);
                                EnsureDirectory(_workRoot);
                                File.WriteAllText(_cacheFile, rawDetectable, Encoding.UTF8);
                            }
                        } catch {
                            if (File.Exists(_cacheFile)) {
                                rawDetectable = File.ReadAllText(_cacheFile, Encoding.UTF8);
                            }
                        }
                    }

                    List<GameEntry> built = BuildGameIndex(rawDetectable);
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate {
                        _allGames = built;
                        _btnRefresh.Enabled = true;
                        SetStatus(string.Format("Ready - {0} games loaded.", _allGames.Count));
                        PerformSearch(_txtSearch.Text);
                    }));
                } catch (Exception ex) {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate {
                        _btnRefresh.Enabled = true;
                        SetStatus("Failed to load games: " + ex.Message);
                    }));
                }
            });
        }

        private List<GameEntry> BuildGameIndex(string rawDetectable) {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;

            Dictionary<string, GameEntry> byKey = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(rawDetectable)) {
                object parsed = ser.DeserializeObject(rawDetectable);
                object[] arr = parsed as object[];
                if (arr != null) {
                    foreach (object obj in arr) {
                        Dictionary<string, object> d = obj as Dictionary<string, object>;
                        if (d == null) continue;
                        string name = d.ContainsKey("name") && d["name"] != null ? d["name"].ToString().Trim() : "";
                        if (string.IsNullOrEmpty(name)) continue;

                        object[] execs = d.ContainsKey("executables") ? d["executables"] as object[] : null;
                        if (execs == null || execs.Length == 0) continue;

                        List<ExeOption> options = new List<ExeOption>();
                        HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (object exObj in execs) {
                            Dictionary<string, object> exDict = exObj as Dictionary<string, object>;
                            if (exDict == null) continue;
                            string os = exDict.ContainsKey("os") && exDict["os"] != null ? exDict["os"].ToString() : "";
                            if (!string.Equals(os, "win32", StringComparison.OrdinalIgnoreCase)) continue;

                            string rawExe = exDict.ContainsKey("name") && exDict["name"] != null ? exDict["name"].ToString() : "";
                            string clean = SanitizeExeRelativePath(rawExe);
                            if (string.IsNullOrEmpty(clean) || !clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                            if (seenPaths.Add(clean)) {
                                bool isLauncher = exDict.ContainsKey("is_launcher") && exDict["is_launcher"] is bool && (bool)exDict["is_launcher"];
                                options.Add(new ExeOption { RelativePath = clean, IsLauncher = isLauncher });
                            }
                        }
                        if (options.Count == 0) continue;

                        options.Sort(delegate(ExeOption a, ExeOption b) {
                            return a.IsLauncher.CompareTo(b.IsLauncher);
                        });

                        string id = d.ContainsKey("id") && d["id"] != null ? d["id"].ToString() : "";
                        if (!byKey.ContainsKey(name)) {
                            byKey[name] = new GameEntry {
                                Id = id,
                                Name = name,
                                NameLower = name.ToLowerInvariant(),
                                Acronym = GetAcronym(name),
                                Executables = options
                            };
                        }
                    }
                }
            }

            // Merge fallback games.json
            if (File.Exists(_localGamesFile)) {
                string localRaw = File.ReadAllText(_localGamesFile, Encoding.UTF8);
                object[] localArr = ser.DeserializeObject(localRaw) as object[];
                if (localArr != null) {
                    foreach (object obj in localArr) {
                        Dictionary<string, object> d = obj as Dictionary<string, object>;
                        if (d == null) continue;
                        string branch = d.ContainsKey("branch") && d["branch"] != null ? d["branch"].ToString().Trim() : "";
                        if (string.IsNullOrEmpty(branch)) continue;
                        string displayName = Regex.Replace(branch.Replace('-', ' '), @"\b[a-z]", delegate(Match m) {
                            return m.Value.ToUpperInvariant();
                        });
                        if (byKey.ContainsKey(displayName)) continue;

                        List<ExeOption> options = new List<ExeOption>();
                        object exeVal = d.ContainsKey("exe_path") ? d["exe_path"] : null;
                        object[] exeList = exeVal as object[];
                        if (exeList != null) {
                            foreach (object item in exeList) {
                                string p = SanitizeExeRelativePath(item != null ? item.ToString() : "");
                                if (!string.IsNullOrEmpty(p)) options.Add(new ExeOption { RelativePath = p, IsLauncher = false });
                            }
                        } else if (exeVal != null) {
                            string p = SanitizeExeRelativePath(exeVal.ToString());
                            if (!string.IsNullOrEmpty(p)) options.Add(new ExeOption { RelativePath = p, IsLauncher = false });
                        }

                        if (options.Count > 0) {
                            byKey[displayName] = new GameEntry {
                                Id = "local:" + branch,
                                Name = displayName,
                                NameLower = displayName.ToLowerInvariant(),
                                Acronym = GetAcronym(displayName),
                                Executables = options
                            };
                        }
                    }
                }
            }

            List<GameEntry> list = new List<GameEntry>(byKey.Values);
            list.Sort(delegate(GameEntry a, GameEntry b) {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        private void PerformSearch(string query) {
            if (_allGames.Count == 0) return;

            string q = (query ?? "").Trim().ToLowerInvariant();
            List<GameEntry> results = new List<GameEntry>();
            const int limit = 60;

            if (string.IsNullOrEmpty(q)) {
                int take = Math.Min(limit, _allGames.Count);
                for (int i = 0; i < take; i++) results.Add(_allGames[i]);
            } else {
                string[] tokens = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                List<KeyValuePair<int, GameEntry>> direct = new List<KeyValuePair<int, GameEntry>>();

                for (int i = 0; i < _allGames.Count; i++) {
                    GameEntry g = _allGames[i];
                    string nl = g.NameLower;
                    int score = -1;

                    if (nl == q) score = 0;
                    else if (nl.StartsWith(q, StringComparison.Ordinal)) score = 1;
                    else if (g.Acronym.Length > 0 && g.Acronym == q) score = 2;
                    else if (nl.IndexOf(q, StringComparison.Ordinal) >= 0) score = 3;
                    else if (g.Acronym.Length > 0 && g.Acronym.StartsWith(q, StringComparison.Ordinal)) score = 4;
                    else if (tokens.Length > 1) {
                        bool allFound = true;
                        for (int t = 0; t < tokens.Length; t++) {
                            if (nl.IndexOf(tokens[t], StringComparison.Ordinal) < 0) {
                                allFound = false;
                                break;
                            }
                        }
                        if (allFound) score = 5;
                    }

                    if (score >= 0) {
                        direct.Add(new KeyValuePair<int, GameEntry>(score, g));
                    }
                }

                if (direct.Count > 0) {
                    direct.Sort(delegate(KeyValuePair<int, GameEntry> a, KeyValuePair<int, GameEntry> b) {
                        int c = a.Key.CompareTo(b.Key);
                        if (c != 0) return c;
                        c = a.Value.Name.Length.CompareTo(b.Value.Name.Length);
                        if (c != 0) return c;
                        return string.Compare(a.Value.Name, b.Value.Name, StringComparison.OrdinalIgnoreCase);
                    });
                    int take = Math.Min(limit, direct.Count);
                    for (int i = 0; i < take; i++) results.Add(direct[i].Value);
                } else {
                    string qCompact = Regex.Replace(q, "[^a-z0-9]", "");
                    List<KeyValuePair<int, GameEntry>> fuzzy = new List<KeyValuePair<int, GameEntry>>();
                    int maxLenDiff = Math.Max(3, (int)(q.Length * 0.5));
                    int maxAllowed = Math.Max(2, (int)Math.Ceiling(q.Length * 0.45));

                    for (int i = 0; i < _allGames.Count; i++) {
                        GameEntry g = _allGames[i];
                        string nl = g.NameLower;
                        bool isSub = qCompact.Length >= 3 && IsSubsequence(qCompact, nl);
                        int lenDiff = Math.Abs(nl.Length - q.Length);

                        if (!isSub && lenDiff > maxLenDiff) continue;
                        if (q.Length >= 2 && !isSub) {
                            if (nl[0] != q[0] && nl.IndexOf(q.Substring(0, 2), StringComparison.Ordinal) < 0) continue;
                        }

                        string target = (nl.Length > q.Length + 6 && !isSub)
                            ? nl.Substring(0, Math.Min(nl.Length, q.Length + 3))
                            : nl;
                        int dist = EditDistance(q, target);
                        if (isSub || dist <= maxAllowed) {
                            fuzzy.Add(new KeyValuePair<int, GameEntry>(isSub ? dist : dist + 2, g));
                        }
                    }

                    fuzzy.Sort(delegate(KeyValuePair<int, GameEntry> a, KeyValuePair<int, GameEntry> b) {
                        int c = a.Key.CompareTo(b.Key);
                        if (c != 0) return c;
                        return a.Value.Name.Length.CompareTo(b.Value.Name.Length);
                    });
                    int take = Math.Min(limit, fuzzy.Count);
                    for (int i = 0; i < take; i++) results.Add(fuzzy[i].Value);
                }
            }

            _lstGames.BeginUpdate();
            _lstGames.Items.Clear();
            for (int i = 0; i < results.Count; i++) {
                _lstGames.Items.Add(results[i]);
            }
            if (_lstGames.Items.Count > 0) {
                _lstGames.SelectedIndex = 0;
            } else {
                _cmbExe.Items.Clear();
            }
            _lstGames.EndUpdate();
        }

        private void UpdateSelectedGameExeOptions() {
            _cmbExe.Items.Clear();
            GameEntry g = _lstGames.SelectedItem as GameEntry;
            if (g == null) return;
            foreach (ExeOption opt in g.Executables) {
                _cmbExe.Items.Add(opt);
            }
            if (_cmbExe.Items.Count > 0) {
                _cmbExe.SelectedIndex = 0;
            }
        }

        private void StartSelectedQuest() {
            GameEntry g = _lstGames.SelectedItem as GameEntry;
            ExeOption exeOpt = _cmbExe.SelectedItem as ExeOption;
            if (g == null || exeOpt == null) {
                MessageBox.Show("Please select a game and executable first.", "Discord Quest Manager",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int mins = (int)_numMinutes.Value;
            try {
                EnsureBaseTimer();
                string targetExe = Path.Combine(_gamesRoot, exeOpt.RelativePath);
                string targetParent = Path.GetDirectoryName(targetExe);
                EnsureDirectory(targetParent);
                bool needsCopy = !File.Exists(targetExe) ||
                    File.GetLastWriteTimeUtc(_baseTimerExe) > File.GetLastWriteTimeUtc(targetExe);
                if (needsCopy) {
                    try {
                        File.Copy(_baseTimerExe, targetExe, true);
                    } catch (IOException) {
                        if (!File.Exists(targetExe)) throw;
                    }
                }

                ProcessStartInfo psi = new ProcessStartInfo(targetExe, "--minimized " + mins);
                psi.WorkingDirectory = targetParent;
                psi.UseShellExecute = false;
                Process proc = Process.Start(psi);

                DateTime endUtc = DateTime.UtcNow.AddMinutes(mins);
                ListViewItem row = new ListViewItem(g.Name);
                row.SubItems.Add(exeOpt.RelativePath);
                row.SubItems.Add(proc.Id.ToString());
                row.SubItems.Add(FormatRemaining(endUtc - DateTime.UtcNow));
                row.SubItems.Add("Running");

                RunningQuest rq = new RunningQuest {
                    GameName = g.Name,
                    ExeName = exeOpt.RelativePath,
                    Pid = proc.Id,
                    RunDir = _gamesRoot,
                    Proc = proc,
                    EndTimeUtc = endUtc,
                    CleanedUp = false,
                    Row = row
                };
                row.Tag = rq;

                _runningQuests.Add(rq);
                _lvRunning.Items.Add(row);
                SetStatus(string.Format("Started '{0}' ({1} min, PID {2}) in background.", g.Name, mins, proc.Id));
            } catch (Exception ex) {
                MessageBox.Show("Failed to start quest: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateRunningQuests() {
            DateTime now = DateTime.UtcNow;
            for (int i = _runningQuests.Count - 1; i >= 0; i--) {
                RunningQuest rq = _runningQuests[i];
                if (rq.CleanedUp) {
                    _lvRunning.Items.Remove(rq.Row);
                    _runningQuests.RemoveAt(i);
                    continue;
                }

                bool exited = false;
                try {
                    exited = rq.Proc.HasExited;
                } catch {
                    exited = true;
                }

                if (exited) {
                    CleanupQuestDir(rq);
                    _lvRunning.Items.Remove(rq.Row);
                    _runningQuests.RemoveAt(i);
                    SetStatus(string.Format("Finished '{0}' (PID {1}) and removed from list.", rq.GameName, rq.Pid));
                } else {
                    TimeSpan rem = rq.EndTimeUtc - now;
                    if (rem.TotalSeconds < 0) rem = TimeSpan.Zero;
                    rq.Row.SubItems[3].Text = FormatRemaining(rem);
                }
            }
        }

        private void EndSelectedTasks() {
            if (_lvRunning.SelectedItems.Count == 0) return;
            List<RunningQuest> targets = new List<RunningQuest>();
            foreach (ListViewItem item in _lvRunning.SelectedItems) {
                RunningQuest rq = item.Tag as RunningQuest;
                if (rq != null) targets.Add(rq);
            }
            foreach (RunningQuest rq in targets) {
                StopQuest(rq);
            }
        }

        private void EndAllTasks() {
            for (int i = _runningQuests.Count - 1; i >= 0; i--) {
                StopQuest(_runningQuests[i]);
            }
        }

        private void StopQuest(RunningQuest rq) {
            if (rq.CleanedUp) return;
            try {
                if (!rq.Proc.HasExited) {
                    rq.Proc.Kill();
                    rq.Proc.WaitForExit(1500);
                }
            } catch {
            }
            CleanupQuestDir(rq);
            _lvRunning.Items.Remove(rq.Row);
            _runningQuests.Remove(rq);
            SetStatus(string.Format("Stopped '{0}' (PID {1}).", rq.GameName, rq.Pid));
        }

        private void CleanupQuestDir(RunningQuest rq) {
            if (rq.CleanedUp) return;
            rq.CleanedUp = true;
        }

        private void CleanGamesFolder() {
            if (_runningQuests.Count > 0) {
                MessageBox.Show("Please stop all running quest processes before cleaning the Games folder.",
                    "Discord Quest Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try {
                int removed = 0;
                if (Directory.Exists(_gamesRoot)) {
                    Directory.Delete(_gamesRoot, true);
                    removed++;
                }
                if (Directory.Exists(_workRoot)) {
                    string[] oldRuns = Directory.GetDirectories(_workRoot, "run_*");
                    foreach (string dir in oldRuns) {
                        Directory.Delete(dir, true);
                        removed++;
                    }
                }
                SetStatus(removed > 0 ? "Cleaned Games folder." : "Games folder is already clean.");
            } catch (Exception ex) {
                MessageBox.Show("Could not clean Games folder: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void QuestManagerForm_FormClosing(object sender, FormClosingEventArgs e) {
            int activeCount = 0;
            for (int i = 0; i < _runningQuests.Count; i++) {
                if (!_runningQuests[i].CleanedUp) activeCount++;
            }
            if (activeCount > 0) {
                DialogResult res = MessageBox.Show(
                    string.Format("{0} quest process(es) are still running. Stop all and exit?", activeCount),
                    "Discord Quest Manager",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res != DialogResult.Yes) {
                    e.Cancel = true;
                    return;
                }
                EndAllTasks();
            }
        }

        private static readonly string EmbeddedTimerSource =
@"using System;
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
            if (string.Equals(a, ""--headless"", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, ""-headless"", StringComparison.OrdinalIgnoreCase)) {
                headless = true;
            } else if (string.Equals(a, ""--minimized"", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(a, ""-minimized"", StringComparison.OrdinalIgnoreCase)) {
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
        f.Text = ""Quest Timer"";

        Label l = null;
        if (headless) {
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
                Text = string.Format(""{0:D2}:00"", mins),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font(""Segoe UI"", 22, FontStyle.Bold)
            };
            f.Controls.Add(l);
        }

        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (o, e) => {
            s--;
            if (l != null) {
                l.Text = string.Format(""{0:D2}:{1:D2}"", s / 60, s % 60);
            }
            if (s <= 0) {
                t.Stop();
                f.Close();
            }
        };
        t.Start();
        Application.Run(f);
    }
}";

        private void EnsureBaseTimer() {
            EnsureDirectory(_workRoot);
            string sourcePath = _timerSource;
            bool usingEmbedded = !File.Exists(sourcePath);

            bool needsBuild = !File.Exists(_baseTimerExe);
            if (!needsBuild) {
                DateTime refTime = usingEmbedded
                    ? File.GetLastWriteTimeUtc(Application.ExecutablePath)
                    : File.GetLastWriteTimeUtc(sourcePath);
                if (refTime > File.GetLastWriteTimeUtc(_baseTimerExe)) {
                    needsBuild = true;
                }
            }
            if (!needsBuild) return;

            if (usingEmbedded) {
                sourcePath = Path.Combine(_workRoot, "timer_embedded.cs");
                File.WriteAllText(sourcePath, EmbeddedTimerSource, Encoding.UTF8);
            }

            string csc = "C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe";
            if (!File.Exists(csc)) csc = "C:\\Windows\\Microsoft.NET\\Framework\\v4.0.30319\\csc.exe";
            if (!File.Exists(csc)) {
                throw new Exception("Cannot find csc.exe (.NET Framework 4.x).");
            }

            ProcessStartInfo psi = new ProcessStartInfo(csc,
                string.Format("/nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll \"/out:{0}\" \"{1}\"",
                    _baseTimerExe, sourcePath));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            Process p = Process.Start(psi);
            p.WaitForExit();
            if (p.ExitCode != 0) {
                throw new Exception("Failed to compile timer.cs.");
            }
        }

        private static string FormatRemaining(TimeSpan ts) {
            int totalMins = (int)ts.TotalMinutes;
            return string.Format("{0:D2}:{1:D2}", totalMins, ts.Seconds);
        }

        private static void EnsureDirectory(string path) {
            if (!Directory.Exists(path)) {
                Directory.CreateDirectory(path);
            }
        }

        private static string SanitizeExeRelativePath(string exeName) {
            if (string.IsNullOrEmpty(exeName)) return "";
            string clean = exeName.Trim();
            clean = Regex.Replace(clean, @"^>+", "");
            clean = Regex.Replace(clean, @"^(\.\.[/\\])+", "");
            clean = Regex.Replace(clean, @"^[/\\]+", "");
            clean = clean.Replace('/', '\\');
            clean = Regex.Replace(clean, @"[\*\?""<>\|:]", "");
            return clean;
        }

        private static string GetAcronym(string text) {
            MatchCollection words = Regex.Matches(text.ToLowerInvariant(), "[a-z0-9]+");
            if (words.Count < 2) return "";
            StringBuilder sb = new StringBuilder(words.Count);
            foreach (Match w in words) {
                sb.Append(w.Value[0]);
            }
            return sb.ToString();
        }

        private static bool IsSubsequence(string needle, string haystack) {
            int ni = 0;
            for (int hi = 0; hi < haystack.Length; hi++) {
                if (haystack[hi] == needle[ni]) {
                    ni++;
                    if (ni == needle.Length) return true;
                }
            }
            return false;
        }

        private static int EditDistance(string s, string t) {
            int n = s.Length;
            int m = t.Length;
            if (n == 0) return m;
            if (m == 0) return n;
            int[] prev = new int[m + 1];
            int[] curr = new int[m + 1];
            for (int j = 0; j <= m; j++) prev[j] = j;
            for (int i = 1; i <= n; i++) {
                curr[0] = i;
                char sc = s[i - 1];
                for (int j = 1; j <= m; j++) {
                    int cost = (sc == t[j - 1]) ? 0 : 1;
                    int del = prev[j] + 1;
                    int ins = curr[j - 1] + 1;
                    int sub = prev[j - 1] + cost;
                    int min = del < ins ? del : ins;
                    if (sub < min) min = sub;
                    curr[j] = min;
                }
                int[] tmp = prev; prev = curr; curr = tmp;
            }
            return prev[m];
        }

        [STAThread]
        static void Main() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new QuestManagerForm());
        }
    }
}
