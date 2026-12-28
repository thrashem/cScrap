using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static class CScrap
{
    [STAThread]
    static int Main()
    {
        bool ok = false;
        try { ok = Save(); }
        catch (Exception) { }   // 失敗は赤の表示で知らせる

        Application.Run(new Popup(ok));
        return ok ? 0 : 1;
    }

    // テキストがなければ false
    static bool Save()
    {
        string text = Clipboard.GetText(TextDataFormat.UnicodeText);
        if (string.IsNullOrEmpty(text)) return false;

        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "cScrap");
        Directory.CreateDirectory(dir);

        DateTime now = DateTime.Now;
        string path = Path.Combine(dir, now.ToString("yyyyMMdd") + ".md");

        // 本文はそのまま。末尾に改行がないときだけ補う
        if (!text.EndsWith("\n")) text += "\r\n";

        string entry = "## " + now.ToString("HH':'mm':'ss") + "\r\n\r\n"
                     + "```\r\n" + text + "```\r\n\r\n";

        File.AppendAllText(path, entry, new UTF8Encoding(false));
        return true;
    }
}

// ポインタの横に一瞬だけ出るマーク（背景は透明）
class Popup : Form
{
    const int WS_EX_TOPMOST = 0x00000008;
    const int WS_EX_TRANSPARENT = 0x00000020;   // クリックは下の窓へ通す
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_LAYERED = 0x00080000;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int FADE = 200;
    const int SIDE = 40;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst,
        ref Point pos, ref Size size, IntPtr src, ref Point srcPos, int key, ref Blend blend, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);

    readonly Timer timer = new Timer();
    readonly Stopwatch watch = new Stopwatch();
    readonly Bitmap image;
    readonly int life;

    public Popup(bool ok)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(SIDE, SIDE);
        image = Draw(ok);
        life = ok ? 500 : 1500;

        // ポインタの右下。画面からはみ出すときは内側へ寄せる
        Point p = Cursor.Position;
        Rectangle area = Screen.FromPoint(p).WorkingArea;
        int x = Math.Min(p.X + 12, area.Right - SIDE);
        int y = Math.Min(p.Y + 12, area.Bottom - SIDE);
        Location = new Point(x, y);

        // 最後の0.2秒で薄くして閉じる
        timer.Interval = 15;
        timer.Tick += delegate
        {
            long rest = life - watch.ElapsedMilliseconds;
            if (rest <= 0) { timer.Stop(); Close(); }
            else if (rest < FADE) Render((byte)(255 * rest / FADE));
        };
        Shown += delegate { Render(255); watch.Start(); timer.Start(); };
    }

    // 白い縁取りを先に描き、その上に色の線を重ねる
    public static Bitmap Draw(bool ok)
    {
        Bitmap bmp = new Bitmap(SIDE, SIDE, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        using (GraphicsPath path = new GraphicsPath())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (ok)
            {
                path.AddLines(new Point[] { new Point(8, 21), new Point(16, 29), new Point(32, 11) });
            }
            else
            {
                path.AddLine(11, 11, 29, 29);
                path.StartFigure();
                path.AddLine(29, 11, 11, 29);
            }
            Color color = ok ? Color.FromArgb(34, 160, 84) : Color.FromArgb(214, 48, 49);
            using (Pen edge = RoundPen(Color.White, 9)) g.DrawPath(edge, path);
            using (Pen line = RoundPen(color, 5)) g.DrawPath(line, path);
        }
        return bmp;
    }

    static Pen RoundPen(Color color, float width)
    {
        Pen pen = new Pen(color, width);
        pen.StartCap = LineCap.Round;
        pen.EndCap = LineCap.Round;
        pen.LineJoin = LineJoin.Round;
        return pen;
    }

    // 透明度を持つ画像をそのまま窓にする
    void Render(byte alpha)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = image.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(memory, bitmap);
        try
        {
            Point pos = Location;
            Point from = Point.Empty;
            Size size = image.Size;
            Blend blend = new Blend();
            blend.Alpha = alpha;
            blend.Format = 1;   // AC_SRC_ALPHA
            UpdateLayeredWindow(Handle, screen, ref pos, ref size, memory, ref from, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(memory, old);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    // 作業中のウインドウからフォーカスを奪わない
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW
                        | WS_EX_LAYERED | WS_EX_NOACTIVATE;
            return cp;
        }
    }
}