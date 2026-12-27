using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Forms;

sealed class DoubleDetector : Form {
    class Event {
        public DateTime At;
        public string Kind;
        public int Line;
    }
    static readonly Regex ColorCode = new Regex(@"\x1b\[[0-9;]*m");
    static readonly Regex Game = new Regex(@"^(?:> )?\[(\d\d:\d\d:\d\d)\] \[(?:main|Render thread)/INFO\]: (Stopping!$|Loading Minecraft\b|Connecting to )");
    static readonly Regex ExitLine = new Regex(@"^(\d\d:\d\d:\d\d)(?:[,.]\d+)? \[MinecraftLauncher\] Child process closed\b");
    static List<Event> Read(TextReader reader, DateTime modified) {
        var rows = new List<Event>();
        string line;
        int n = 0;
        while ((line = reader.ReadLine()) != null) {
            n++;
            string clean = ColorCode.Replace(line, "").Trim();
            Match m = Game.Match(clean);
            string kind = m.Success ? m.Groups[2].Value.Trim() : "Exit";
            if (!m.Success) m = ExitLine.Match(clean);
            TimeSpan t;
            if (!m.Success || !TimeSpan.TryParse(m.Groups[1].Value, out t) || t.TotalDays >= 1) continue;
            rows.Add(new Event { At = modified.Date.Add(t), Kind = kind, Line = n });
        }
        DateTime last = modified;
        for (int i = rows.Count-1; i >= 0; i--) {
            var e = rows[i];
            e.At = last.Date.Add(e.At.TimeOfDay);
            if (e.At > last.AddHours(12)) e.At = e.At.AddDays(-1);
            last = e.At;
        }
        return rows;
    }
    static bool IsGame(string title) {
        return Regex.IsMatch(title, @"^Minecraft\b", RegexOptions.IgnoreCase) && title.IndexOf("Launcher", StringComparison.OrdinalIgnoreCase) < 0;
    }
    static bool Nearby(Event stop, Event exit) {
        return stop != null && exit.Kind == "Exit" && exit.At >= stop.At && (exit.At-stop.At).TotalSeconds <= 15;
    }
    static int Test() {
        string sample = "> \x1b[1m[23:59:59] [Render thread/INFO]: Stopping!\n00:00:02,123 [MinecraftLauncher] Child process closed with exit code: 0\n[00:00:03] [Render thread/INFO]: [CHAT] Stopping!";
        var a = Read(new StringReader(sample), new DateTime(2025,1,2,0,1,0));
        return a.Count == 2 && a[0].Kind == "Stopping!" && a[0].At.Day == 1 && Nearby(a[0],a[1]) && IsGame("Minecraft* 1.21") && !IsGame("Minecraft Launcher") ? 0 : 1;
    }
    string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @".tlauncher\logs\launcher.log");
    RichTextBox report = new RichTextBox();
    Color mint = Color.FromArgb(105,226,197), dim = Color.FromArgb(173,186,209);
    void Line(string text, Color color) {
        report.SelectionStart = report.TextLength;
        report.SelectionColor = color;
        report.AppendText(text + Environment.NewLine);
    }
    void Scan() {
        report.Clear();
        Line("ОКНА MINECRAFT    /    " + DateTime.Now.ToString("HH:mm:ss"), mint);
        var active = new Dictionary<int,DateTime>();
        foreach (string name in new string[] {"java", "javaw"}) {
            foreach (Process p in Process.GetProcessesByName(name)) using(p) {
                try {
                    if (!IsGame(p.MainWindowTitle)) continue;
                    active[p.Id] = p.StartTime;
                    Line("PID " + p.Id + "     Запуск  " + p.StartTime.ToString("dd.MM.yyyy HH:mm:ss"), Color.White);
                } catch (Exception) { Line("Не удалось прочитать сведения об одном процессе.", dim); }
            }
        }
        if (active.Count == 0) Line("Окна по заголовку не найдены. Сравнение недоступно.", dim);
        Line("\nЖУРНАЛ    /    " + Path.GetFileName(file), mint);
        try {
            List<Event> events;
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream)) events = Read(reader, File.GetLastWriteTime(file));
            Event stop = null;
            int stops = 0;
            foreach (var e in events) {
                string time = e.At.ToString("dd.MM  HH:mm:ss") + "     ";
                if (e.Kind == "Stopping!") {
                    stop = e;
                    stops++;
                    Line(time + "Игра начала завершение   ·   строка " + e.Line, Color.White);
                    foreach (var p in active) if (p.Value < e.At)
                        Line("      Возможное пересечение с текущим PID " + p.Key, Color.FromArgb(255,194,103));
                } else {
                    if (Nearby(stop,e)) Line(time + "Рядом по времени завершился дочерний процесс", dim);
                    if (e.Kind == "Connecting to") Line(time + "Попытка подключения", dim);
                    if (e.Kind == "Loading Minecraft") Line(time + "Загрузка игры", dim);
                    stop = null;
                }
            }
            if (stops == 0) Line("Нет записей Stopping! Данных для сравнения недостаточно.", Color.Khaki);
            else Line("\nЗаписей об остановке игры — " + stops, mint);
        } catch (IOException) { Line("Не удалось открыть журнал. Выберите launcher.log или latest.log.", Color.Khaki); }
          catch (UnauthorizedAccessException) { Line("Нет доступа к журналу.", Color.Khaki); }
        report.Select(report.TextLength,0);
        report.ScrollToCaret();
    }
    Button ActionButton(string text, int x) {
        var b = new Button { Text = text, Left = x, Top = 22, Width = 142, Height = 36, FlatStyle = FlatStyle.Flat, ForeColor = mint, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        Controls.Add(b);
        return b;
    }
    DoubleDetector() {
        Text = "DoubleDetector  /  Legacy Launcher";
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(15,19,28);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(800,560);
        MinimumSize = new Size(730,475);
        Controls.Add(new Label { Text = "DoubleDetector", Font = new Font("Segoe UI",19,FontStyle.Bold), ForeColor = Color.White, Left = 20, Top = 20, AutoSize = true });
        ActionButton("Открыть лог",478).Click += delegate {
            using(var d = new OpenFileDialog { Filter = "Журналы|*.log;*.txt" }) if(d.ShowDialog() == DialogResult.OK) { file = d.FileName; Scan(); }
        };
        ActionButton("Обновить",634).Click += delegate { Scan(); };
        report.SetBounds(24,80,752,385);
        report.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        report.BackColor = Color.FromArgb(25,32,45);
        report.BorderStyle = BorderStyle.None;
        report.ReadOnly = true;
        report.DetectUrls = false;
        Controls.Add(report);
        Controls.Add(new Label { Left=24, Top=480, Width=752, Height=76, Anchor=AnchorStyles.Left | AnchorStyles.Bottom | AnchorStyles.Right, ForeColor=dim, Text="Даты рассчитаны по времени изменения файла. В журнале нет PID остановленной игры.\nСовпадение не доказывает использование чита или непрерывность сессии.\nПроверяйте только с согласия владельца. Данные остаются на ПК." });
        Shown += delegate { Scan(); };
    }
    [STAThread] static int Main(string[] args) {
        if (args.Length == 1 && args[0] == "--test") return Test();
        Application.EnableVisualStyles();
        Application.Run(new DoubleDetector());
        return 0;
    }
}
