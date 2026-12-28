using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

class Memo
{
    public string Date;   // yyyyMMdd
    public string Time;   // HH:mm:ss
    public int No;        // ファイル内の順番
    public string Body;
}

class Item
{
    public string Label;
    public string Date;
    public Memo Memo;
    public override string ToString() { return Label; }
}

class CView : Form
{
    static readonly Regex Entry = new Regex(
        @"^## (\d\d:\d\d:\d\d)\r?\n\r?\n```\r?\n(.*?)^```\r?$\n?(?=\s*(?:^## \d\d:\d\d:\d\d\r?$|\z))",
        RegexOptions.Multiline | RegexOptions.Singleline);

    readonly string dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "cScrap");

    readonly TextBox search = new TextBox();
    readonly ListBox dates = new ListBox();
    readonly ListBox list = new ListBox();
    readonly RichTextBox body = new RichTextBox();
    readonly SplitContainer outer = new SplitContainer();
    readonly SplitContainer inner = new SplitContainer();
    readonly Timer delay = new Timer();

    List<Memo> memos = new List<Memo>();   // 新しい順
    string stamp = null;
    bool filling = false;

    CView()
    {
        Text = "cView";
        ClientSize = new Size(1280, 760);
        StartPosition = FormStartPosition.CenterScreen;
        Font = PickFont();   // 全ペインに引き継がれる
        KeyPreview = true;

        search.Dock = DockStyle.Top;
        dates.Dock = DockStyle.Fill;
        dates.IntegralHeight = false;
        list.Dock = DockStyle.Fill;
        list.IntegralHeight = false;
        body.Dock = DockStyle.Fill;
        body.ReadOnly = true;
        body.BackColor = SystemColors.Window;
        body.DetectUrls = false;
        body.HideSelection = false;
        body.Font = Font;
        // 日本語だけ別フォントに差し替わるのを防ぐ
        body.LanguageOption = (RichTextBoxLanguageOptions)0;

        outer.Dock = DockStyle.Fill;
        inner.Dock = DockStyle.Fill;
        outer.FixedPanel = FixedPanel.Panel1;
        inner.FixedPanel = FixedPanel.Panel1;
        outer.Panel1.Controls.Add(dates);
        outer.Panel2.Controls.Add(inner);
        inner.Panel1.Controls.Add(list);
        inner.Panel2.Controls.Add(body);
        Controls.Add(outer);
        Controls.Add(search);

        // 打つ手が少し止まったら絞り込む
        delay.Interval = 150;
        delay.Tick += delegate { delay.Stop(); FillDates(null, null); };
        search.TextChanged += delegate { delay.Stop(); delay.Start(); };
        search.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down) { list.Focus(); e.Handled = true; }
        };
        dates.SelectedIndexChanged += delegate { if (!filling) FillList(null); };
        list.SelectedIndexChanged += delegate { if (!filling) ShowBody(); };
        body.KeyDown += CopyPlain;

        // 単語単位の選択を止める。falseを入れるだけでは効かないため、一度trueにする
        Shown += delegate
        {
            body.AutoWordSelection = true;
            body.AutoWordSelection = false;
        };

        Load += delegate
        {
            outer.SplitterDistance = 160;
            inner.SplitterDistance = 420;
            Reload();
        };
        // cScrapで増えた分は、戻ってきたときに読み直す
        Activated += delegate { if (stamp != null) Reload(); };
    }

    // UDEV Gothic JPDOC がなければ MS ゴシック
    static Font PickFont()
    {
        const float size = 16f;
        Font font = new Font("UDEV Gothic JPDOC", size);
        if (font.Name == "UDEV Gothic JPDOC") return font;
        font.Dispose();
        return new Font("MS Gothic", size);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.Escape)
        {
            search.Clear();
            search.Focus();
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    // 選択範囲は書式なしのテキストとしてコピーする
    void CopyPlain(object sender, KeyEventArgs e)
    {
        if (!e.Control || (e.KeyCode != Keys.C && e.KeyCode != Keys.Insert)) return;
        e.Handled = true;
        e.SuppressKeyPress = true;
        if (body.SelectionLength == 0) return;
        try { Clipboard.SetText(body.SelectedText.Replace("\r\n", "\n").Replace("\n", "\r\n")); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }

    void Reload()
    {
        try
        {
            string[] files = Directory.Exists(dir)
                ? Directory.GetFiles(dir, "????????.md") : new string[0];
            Array.Sort(files, StringComparer.Ordinal);
            Array.Reverse(files);

            StringBuilder sb = new StringBuilder();
            foreach (string f in files)
            {
                FileInfo info = new FileInfo(f);
                sb.Append(f).Append(info.Length).Append(info.LastWriteTimeUtc.Ticks);
            }
            if (sb.ToString() == stamp) return;

            List<Memo> loaded = new List<Memo>();
            foreach (string f in files)
            {
                string text;
                using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(fs, Encoding.UTF8))
                    text = reader.ReadToEnd();

                MatchCollection found = Entry.Matches(text);
                for (int i = found.Count - 1; i >= 0; i--)
                {
                    Memo m = new Memo();
                    m.Date = Path.GetFileNameWithoutExtension(f);
                    m.Time = found[i].Groups[1].Value;
                    m.No = i;
                    m.Body = found[i].Groups[2].Value.Replace("\r\n", "\n");
                    if (m.Body.EndsWith("\n")) m.Body = m.Body.Substring(0, m.Body.Length - 1);
                    loaded.Add(m);
                }
            }

            Item d = dates.SelectedItem as Item;
            Item l = list.SelectedItem as Item;
            memos = loaded;
            stamp = sb.ToString();
            Text = "cView";
            FillDates(d == null ? null : d.Date, l == null ? null : l.Memo);
        }
        catch (Exception ex)
        {
            Text = "cView - 読み込めません: " + ex.Message;
            if (stamp == null) stamp = "";
        }
    }

    bool Hit(Memo m)
    {
        return search.Text.Length == 0
            || m.Body.IndexOf(search.Text, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // 左: ヒットのある日だけを並べる
    void FillDates(string keepDate, Memo keep)
    {
        filling = true;
        dates.BeginUpdate();
        dates.Items.Clear();
        if (search.Text.Length > 0) dates.Items.Add(new Item { Label = "すべて" });

        string last = null;
        foreach (Memo m in memos)
        {
            if (m.Date == last || !Hit(m)) continue;
            last = m.Date;
            string label = m.Date.Substring(0, 4) + "/" + m.Date.Substring(4, 2) + "/" + m.Date.Substring(6, 2);
            dates.Items.Add(new Item { Label = label, Date = m.Date });
        }

        int index = dates.Items.Count > 0 ? 0 : -1;
        for (int i = 0; i < dates.Items.Count; i++)
            if (((Item)dates.Items[i]).Date == keepDate) index = i;
        dates.SelectedIndex = index;
        dates.EndUpdate();
        filling = false;

        FillList(keep);
    }

    // 中: 時刻と1行目
    void FillList(Memo keep)
    {
        Item d = dates.SelectedItem as Item;
        filling = true;
        list.BeginUpdate();
        list.Items.Clear();
        int index = -1;
        if (d != null)
        {
            foreach (Memo m in memos)
            {
                if ((d.Date != null && m.Date != d.Date) || !Hit(m)) continue;
                string head = m.Body.TrimStart();
                int end = head.IndexOf('\n');
                if (end >= 0) head = head.Substring(0, end);
                if (head.Length > 100) head = head.Substring(0, 100);
                string day = d.Date == null ? m.Date.Substring(4, 2) + "/" + m.Date.Substring(6, 2) + " " : "";
                list.Items.Add(new Item { Label = day + m.Time.Substring(0, 5) + "  " + head.Replace('\t', ' '), Memo = m });

                if (keep != null && keep.Date == m.Date && keep.Time == m.Time && keep.No == m.No)
                    index = list.Items.Count - 1;
            }
        }
        if (index < 0 && list.Items.Count > 0) index = 0;
        list.SelectedIndex = index;
        list.EndUpdate();
        filling = false;
        ShowBody();
    }

    // 右: 本文。一致した箇所に色を付ける
    void ShowBody()
    {
        Item l = list.SelectedItem as Item;
        body.Clear();
        if (l == null) return;
        body.Text = l.Memo.Body;

        string word = search.Text;
        int first = -1;
        if (word.Length > 0)
        {
            string text = body.Text;
            int at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            first = at;
            for (int n = 0; at >= 0 && n < 500; n++)
            {
                body.Select(at, word.Length);
                body.SelectionBackColor = Color.Yellow;
                at = text.IndexOf(word, at + word.Length, StringComparison.OrdinalIgnoreCase);
            }
        }
        body.Select(first < 0 ? 0 : first, 0);
        body.ScrollToCaret();
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new CView());
    }
}