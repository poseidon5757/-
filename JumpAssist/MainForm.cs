using System.Diagnostics;
using System.Drawing;
using System.Text;

namespace JumpAssist;

public sealed class MainForm : Form
{
    private const int HotKeyId = 0x4A4D;
    private const int WmHotKey = 0x0312;

    private readonly ComboBox windowList = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button refreshButton = new() { Text = "刷新窗口", Width = 90 };
    private readonly Button selectButton = new() { Text = "选择窗口", Width = 90 };
    private readonly Button startButton = new() { Text = "开始自动", Width = 100 };
    private readonly Button stopButton = new() { Text = "停止 (F8)", Width = 100 };
    private readonly Button setPlayerButton = new() { Text = "校准棋子", Width = 90 };
    private readonly Button clearPlayerButton = new() { Text = "清除棋子", Width = 90 };
    private readonly TrackBar thresholdBar = new() { Minimum = 15, Maximum = 80, Value = 38, Width = 160 };
    private readonly TrackBar distanceBar = new() { Minimum = 80, Maximum = 300, Value = 165, Width = 160 };
    private readonly Label statusLabel = new() { AutoSize = true };
    private readonly Label frameLabel = new() { AutoSize = true };
    private readonly PictureBox preview = new()
    {
        BorderStyle = BorderStyle.FixedSingle,
        SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(22, 22, 22)
    };

    private readonly BlockDetector detector = new();
    private readonly System.Windows.Forms.Timer captureTimer = new() { Interval = 120 };
    private CancellationTokenSource runCts = new();
    private IntPtr selectedWindow;
    private bool isRunning;
    private bool calibratingPlayer;
    private volatile int calibratedDistance = 165;
    private DateTime lastPress = DateTime.MinValue;
    private DateTime lastFrame = DateTime.MinValue;

    public MainForm()
    {
        Text = "JumpAssist - 本地辅助";
        Width = 1120;
        Height = 760;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 600);
        FormClosing += (_, _) => StopRunning();

        BuildLayout();
        RefreshWindowList();
        NativeMethods.RegisterHotKey(Handle, HotKeyId, 0, 0x77); // F8

        refreshButton.Click += (_, _) => RefreshWindowList();
        selectButton.Click += (_, _) => SelectWindow();
        startButton.Click += (_, _) => StartRunning();
        stopButton.Click += (_, _) => StopRunning();
        setPlayerButton.Click += (_, _) => BeginPlayerCalibration();
        clearPlayerButton.Click += (_, _) =>
        {
            detector.PlayerPoint = null;
            calibratingPlayer = false;
            statusLabel.Text = "棋子校准已清除";
        };
        thresholdBar.ValueChanged += (_, _) =>
            detector.EdgeThreshold = thresholdBar.Value;
        distanceBar.ValueChanged += (_, _) =>
            calibratedDistance = distanceBar.Value;
        preview.MouseDown += PreviewMouseDown;

        captureTimer.Tick += (_, _) => CaptureAndDetect();
        captureTimer.Start();
    }

    private void BuildLayout()
    {
        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 92,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(8)
        };

        windowList.Width = 320;
        top.Controls.Add(windowList);
        top.Controls.Add(refreshButton);
        top.Controls.Add(selectButton);
        top.Controls.Add(startButton);
        top.Controls.Add(stopButton);
        top.Controls.Add(setPlayerButton);
        top.Controls.Add(clearPlayerButton);

        top.Controls.Add(new Label { Text = "边缘阈值", AutoSize = true, Padding = new Padding(4, 10, 2, 0) });
        top.Controls.Add(thresholdBar);
        top.Controls.Add(new Label { Text = "基准距离", AutoSize = true, Padding = new Padding(4, 10, 2, 0) });
        top.Controls.Add(distanceBar);
        top.Controls.Add(statusLabel);

        preview.Dock = DockStyle.Fill;
        frameLabel.Dock = DockStyle.Bottom;
        frameLabel.Height = 24;

        Controls.Add(preview);
        Controls.Add(frameLabel);
        Controls.Add(top);
    }

    private void RefreshWindowList()
    {
        windowList.Items.Clear();
        var windows = new List<WindowItem>();

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hWnd))
                return true;

            var title = new StringBuilder(256);
            NativeMethods.GetWindowText(hWnd, title, title.Capacity);
            if (title.Length > 0)
                windows.Add(new WindowItem(hWnd, title.ToString()));

            return true;
        }, IntPtr.Zero);

        foreach (var item in windows.OrderBy(w => w.Title))
            windowList.Items.Add(item);

        if (windowList.Items.Count > 0)
            windowList.SelectedIndex = 0;
    }

    private void SelectWindow()
    {
        if (windowList.SelectedItem is WindowItem item)
        {
            selectedWindow = item.Handle;
            statusLabel.Text = $"已选择：{item.Title}";
        }
    }

    private void BeginPlayerCalibration()
    {
        calibratingPlayer = true;
        statusLabel.Text = "请在画面上点击棋子位置";
    }

    private void PreviewMouseDown(object? sender, MouseEventArgs e)
    {
        if (!calibratingPlayer || preview.Image is not Bitmap image)
            return;

        Point framePoint = PreviewPointToFrame(e.Location, preview, image);
        detector.PlayerPoint = framePoint;
        calibratingPlayer = false;
        statusLabel.Text = $"棋子已校准：{framePoint.X},{framePoint.Y}";
    }

    private static Point PreviewPointToFrame(Point previewPoint, PictureBox box, Bitmap frame)
    {
        float scale = Math.Min(
            (float)box.ClientSize.Width / frame.Width,
            (float)box.ClientSize.Height / frame.Height);

        float imageWidth = frame.Width * scale;
        float imageHeight = frame.Height * scale;
        float offsetX = (box.ClientSize.Width - imageWidth) / 2f;
        float offsetY = (box.ClientSize.Height - imageHeight) / 2f;

        int x = (int)((previewPoint.X - offsetX) / scale);
        int y = (int)((previewPoint.Y - offsetY) / scale);
        x = Math.Clamp(x, 0, frame.Width - 1);
        y = Math.Clamp(y, 0, frame.Height - 1);
        return new Point(x, y);
    }

    private void CaptureAndDetect()
    {
        if (selectedWindow == IntPtr.Zero)
            return;

        var frame = ScreenCapture.CaptureWindow(selectedWindow);
        if (frame == null)
            return;

        var result = detector.Detect(frame);
        DrawOverlay(frame, result);

        var old = preview.Image;
        preview.Image = frame;
        old?.Dispose();

        if (result.Target.HasValue)
        {
            statusLabel.Text = result.Player.HasValue
                ? $"检测到棋子与目标，距离 {result.Distance:F0}px"
                : "检测到目标，棋子未检测到";
        }
        else
        {
            statusLabel.Text = "未检测到目标方块";
        }

        frameLabel.Text = $"客户端画面：{frame.Width} x {frame.Height}  |  F8 急停";
        lastFrame = DateTime.Now;
    }

    private static void DrawOverlay(Bitmap frame, DetectionResult result)
    {
        using var g = Graphics.FromImage(frame);
        using var playerPen = new Pen(Color.Lime, 3);
        using var targetPen = new Pen(Color.Red, 3);
        using var candidatePen = new Pen(Color.Yellow, 1);

        foreach (var point in result.Candidates)
            g.DrawEllipse(candidatePen, point.X - 5, point.Y - 5, 10, 10);

        if (result.Player.HasValue)
        {
            var p = result.Player.Value;
            g.DrawEllipse(playerPen, p.X - 8, p.Y - 8, 16, 16);
        }

        if (result.Target.HasValue)
        {
            var t = result.Target.Value;
            g.DrawEllipse(targetPen, t.X - 10, t.Y - 10, 20, 20);
        }

        if (result.Player.HasValue && result.Target.HasValue)
            g.DrawLine(playerPen, result.Player.Value, result.Target.Value);
    }

    private async void StartRunning()
    {
        if (selectedWindow == IntPtr.Zero)
        {
            statusLabel.Text = "请先选择微信窗口";
            return;
        }

        if (isRunning)
            return;

        isRunning = true;
        calibratedDistance = distanceBar.Value;
        runCts.Dispose();
        runCts = new CancellationTokenSource();
        startButton.Enabled = false;
        stopButton.Enabled = true;
        statusLabel.Text = "自动运行中";

        _ = Task.Run(() => AutoLoop(runCts.Token));
        await Task.CompletedTask;
    }

    private void StopRunning()
    {
        if (!isRunning)
            return;

        isRunning = false;
        runCts.Cancel();
        if (InvokeRequired)
            BeginInvoke(() =>
            {
                startButton.Enabled = true;
                stopButton.Enabled = false;
                statusLabel.Text = "已停止";
            });
        else
        {
            startButton.Enabled = true;
            stopButton.Enabled = false;
            statusLabel.Text = "已停止";
        }
    }

    private async Task AutoLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            await Task.Delay(100, token);
            if (DateTime.Now - lastFrame > TimeSpan.FromSeconds(2))
                continue;

            using var frame = ScreenCapture.CaptureWindow(selectedWindow);
            if (frame == null)
                continue;

            var result = detector.Detect(frame);
            if (!result.Target.HasValue || !result.Player.HasValue)
                continue;

            if (result.Distance < 25)
                continue;

            if (DateTime.Now - lastPress < TimeSpan.FromMilliseconds(1400))
                continue;

            double scale = calibratedDistance / 165.0;
            int holdMs = (int)Math.Clamp(result.Distance * 1.08 * scale, 100, 1200);

            BeginInvoke(() => statusLabel.Text =
                $"按压中：距离 {result.Distance:F0}px / 时长 {holdMs}ms");

            HoldPress(selectedWindow, result.Player.Value, holdMs);
            lastPress = DateTime.Now;
        }
    }

    private static void HoldPress(IntPtr hWnd, Point pressPoint, int milliseconds)
    {
        NativeMethods.PostMessage(hWnd, NativeMethods.WM_LBUTTONDOWN,
            (IntPtr)NativeMethods.MK_LBUTTON,
            NativeMethods.MakeLParam(pressPoint.X, pressPoint.Y));
        Thread.Sleep(milliseconds);
        NativeMethods.PostMessage(hWnd, NativeMethods.WM_LBUTTONUP,
            IntPtr.Zero,
            NativeMethods.MakeLParam(pressPoint.X, pressPoint.Y));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.RegisterHotKey(Handle, HotKeyId, 0, 0x77);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotKey && m.WParam.ToInt32() == HotKeyId)
        {
            StopRunning();
            return;
        }

        base.WndProc(ref m);
    }

    private sealed record WindowItem(IntPtr Handle, string Title)
    {
        public override string ToString() => Title;
    }
}