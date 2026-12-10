using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Screens
{
    public class VideoRecorderForm : Form
    {
        private const int BorderBase = 4;
        private static readonly Color HoleKey = Color.FromArgb(255, 255, 0, 255);

        private readonly Rectangle _rect;
        private readonly int _fps;
        private readonly float _scale;
        private readonly int _border;
        private readonly string _ffmpegPath;
        private readonly string _tmpPath;

        private Form _panel;
        private Label _statusLabel;
        private System.Windows.Forms.Timer _timer;
        private DateTime _startTime;

        private readonly object _lock = new object();
        private readonly Queue<string> _stderr = new Queue<string>();

        private Thread _captureThread;
        private Process _ffmpeg;
        private volatile bool _stopRequested;
        private volatile bool _cancelRequested;

        public VideoRecorderForm(Rectangle rect)
        {
            _rect = rect;
            _fps = Settings.GetVideoFps(Settings.Current.VideoFps);
            _scale = GetMonitorScale(rect.Location);
            _border = Math.Max(3, (int)Math.Round(BorderBase * _scale));
            _ffmpegPath = FindFfmpeg();
            _tmpPath = Path.Combine(Path.GetTempPath(),
                "scrns_video_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".mp4");

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = HoleKey;
            TransparencyKey = HoleKey;
            Bounds = new Rectangle(_rect.X - _border, _rect.Y - _border,
                _rect.Width + 2 * _border, _rect.Height + 2 * _border);

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Cancel();
            };
        }

        public void Run()
        {
            Show();
            Update();
            StartCapture();
            BuildPanel();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var brush = new SolidBrush(Color.Red))
            {
                int w = ClientSize.Width, h = ClientSize.Height, b = _border;
                e.Graphics.FillRectangle(brush, 0, 0, w, b);
                e.Graphics.FillRectangle(brush, 0, h - b, w, b);
                e.Graphics.FillRectangle(brush, 0, 0, b, h);
                e.Graphics.FillRectangle(brush, w - b, 0, b, h);
            }
        }

        private int Px(double value)
        {
            return (int)Math.Round(value * _scale);
        }

        private void BuildPanel()
        {
            Color panelBack = Color.FromArgb(37, 37, 38);
            Color accent = Color.FromArgb(220, 0, 0);

            _panel = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                TopMost = true,
                ShowInTaskbar = false,
                KeyPreview = true,
                BackColor = panelBack,
                Size = new Size(Px(216), Px(72))
            };

            var accentStrip = new Panel
            {
                Dock = DockStyle.Top,
                Height = Math.Max(2, Px(3)),
                BackColor = accent
            };

            var dot = new Label
            {
                AutoSize = false,
                ForeColor = accent,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(Px(14), Px(12), Px(20), Px(24)),
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                Text = "●"
            };

            _statusLabel = new Label
            {
                AutoSize = false,
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Bounds = new Rectangle(Px(38), Px(15), Px(160), Px(20)),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
                Text = "Запись  00:00"
            };

            var stopButton = new Button
            {
                Text = "■  Стоп",
                Bounds = new Rectangle(Px(14), Px(42), Px(186), Px(26)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(208, 40, 40),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            stopButton.FlatAppearance.BorderSize = 0;
            stopButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 64, 64);
            stopButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(178, 30, 30);
            stopButton.Click += (s, e) => Stop();

            _panel.Controls.Add(_statusLabel);
            _panel.Controls.Add(dot);
            _panel.Controls.Add(stopButton);
            _panel.Controls.Add(accentStrip);
            _panel.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Cancel();
            };

            _panel.Location = ComputePanelLocation();
            _panel.Show();

            _startTime = DateTime.Now;
            _timer = new System.Windows.Forms.Timer { Interval = 250 };
            _timer.Tick += (s, e) => UpdateStatus();
            _timer.Start();

            _panel.Activate();
        }

        private Point ComputePanelLocation()
        {
            int gap = Px(6);
            Size ps = _panel.Size;
            Rectangle wa = Screen.FromPoint(_rect.Location).WorkingArea;

            Point p = new Point(_rect.Left, _rect.Top - ps.Height - gap);
            if (p.Y < wa.Top) p = new Point(_rect.Left, _rect.Bottom + gap);
            if (p.Y + ps.Height > wa.Bottom) p = new Point(_rect.Left, Math.Max(wa.Top, _rect.Top + gap));
            if (p.X + ps.Width > wa.Right) p.X = Math.Max(wa.Left, wa.Right - ps.Width);
            if (p.X < wa.Left) p.X = wa.Left;
            return p;
        }

        private void UpdateStatus()
        {
            if (_statusLabel == null) return;
            TimeSpan el = DateTime.Now - _startTime;
            _statusLabel.Text = "Запись  " + string.Format("{0:00}:{1:00}", (int)el.TotalMinutes, el.Seconds);
        }

        private void StartCapture()
        {
            if (_ffmpegPath == null)
            {
                MessageBox.Show("Не найден ffmpeg.exe рядом с Screens.exe или в PATH.",
                    "Screens — видео", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Clipper.Terminate();
                return;
            }
            _captureThread = new Thread(CaptureLoop) { IsBackground = true };
            _captureThread.Start();
        }

        private void AppendStderr(string line)
        {
            lock (_lock)
            {
                _stderr.Enqueue(line);
                while (_stderr.Count > 60) _stderr.Dequeue();
            }
        }

        private string StderrTail()
        {
            lock (_lock) return string.Join(Environment.NewLine, _stderr);
        }

        private void CaptureLoop()
        {
            try
            {
                var psi = new ProcessStartInfo(_ffmpegPath)
                {
                    FileName = _ffmpegPath,
                    Arguments = BuildArguments(_rect.Width, _rect.Height, _fps, _tmpPath),
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                _ffmpeg = Process.Start(psi);
                _ffmpeg.ErrorDataReceived += (s, e) => { if (e.Data != null) AppendStderr(e.Data); };
                _ffmpeg.BeginErrorReadLine();

                Stream stdin = _ffmpeg.StandardInput.BaseStream;

                using (var bmp = new Bitmap(_rect.Width, _rect.Height, PixelFormat.Format32bppRgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    var src = new Rectangle(0, 0, _rect.Width, _rect.Height);
                    BitmapData probe = bmp.LockBits(src, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                    int bytes = Math.Abs(probe.Stride) * _rect.Height;
                    bmp.UnlockBits(probe);
                    byte[] buffer = new byte[bytes];

                    WriteFrame(g, bmp, src, buffer, stdin);
                    int sleepMs = Math.Max(1, 1000 / _fps);
                    while (!_stopRequested)
                    {
                        Thread.Sleep(sleepMs);
                        WriteFrame(g, bmp, src, buffer, stdin);
                    }

                    try { stdin.Flush(); } catch { }
                }

                if (_cancelRequested)
                {
                    try { if (!_ffmpeg.HasExited) _ffmpeg.Kill(); } catch { }
                    try { if (File.Exists(_tmpPath)) File.Delete(_tmpPath); } catch { }
                    return;
                }

                _ffmpeg.StandardInput.Close();

                bool exited = _ffmpeg.WaitForExit(5000);
                int code = exited ? _ffmpeg.ExitCode : -1;
                if (!exited)
                {
                    try { _ffmpeg.Kill(); } catch { }
                }

                bool ok = exited && code == 0 && File.Exists(_tmpPath);

                if (!BeginInvokeSafe(() =>
                {
                    if (ok) SaveResult();
                    else ShowEncodeError(code);
                }))
                {
                    if (ok) SaveResult();
                    else ShowEncodeError(code);
                }
            }
            catch (Exception ex)
            {
                try { if (_ffmpeg != null && !_ffmpeg.HasExited) _ffmpeg.Kill(); } catch { }
                try { if (File.Exists(_tmpPath)) File.Delete(_tmpPath); } catch { }
                if (!_cancelRequested)
                {
                    if (!BeginInvokeSafe(() => ShowFatal(ex)))
                        ShowFatal(ex);
                }
            }
            finally
            {
                try { if (_ffmpeg != null) _ffmpeg.Dispose(); } catch { }
            }
        }

        private void WriteFrame(Graphics g, Bitmap bmp, Rectangle src, byte[] buffer, Stream stdin)
        {
            g.CopyFromScreen(_rect.X, _rect.Y, 0, 0, _rect.Size);
            BitmapData data = bmp.LockBits(src, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            stdin.Write(buffer, 0, buffer.Length);
        }

        private static string BuildArguments(int w, int h, int fps, string output)
        {
            return string.Format(
                "-y -f rawvideo -pix_fmt bgr32 -video_size {0}x{1} -framerate {2} -i pipe: " +
                "-c:v libx264 -preset ultrafast -crf 23 -pix_fmt yuv420p " +
                "-vf \"pad=ceil(iw/2)*2:ceil(ih/2)*2\" \"{3}\"",
                w, h, fps, output);
        }

        private bool BeginInvokeSafe(Action action)
        {
            try
            {
                if (IsHandleCreated)
                {
                    BeginInvoke(action);
                    return true;
                }
            }
            catch { }
            return false;
        }

        // Кнопка «Стоп» — нормальное завершение: дописать mp4 и показать «Сохранить как».
        private void Stop()
        {
            lock (_lock)
            {
                if (_stopRequested) return;
                _stopRequested = true;
            }
            if (_timer != null) _timer.Stop();
            Visible = false;
            if (_panel != null) _panel.Visible = false;
        }

        // Escape — отмена: убить кодировщик, удалить временный файл, выйти без диалога.
        private void Cancel()
        {
            lock (_lock)
            {
                if (_stopRequested) return;
                _stopRequested = true;
                _cancelRequested = true;
            }
            if (_timer != null) _timer.Stop();
            Visible = false;
            if (_panel != null) _panel.Visible = false;

            try { if (_ffmpeg != null && !_ffmpeg.HasExited) _ffmpeg.Kill(); } catch { }
            try { if (File.Exists(_tmpPath)) File.Delete(_tmpPath); } catch { }
            Clipper.Terminate();
        }

        private void SaveResult()
        {
            using (var sfd = new SaveFileDialog
            {
                Title = "Сохранить видео",
                Filter = "MP4 (*.mp4)|*.mp4",
                DefaultExt = "mp4",
                FileName = "video-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
            })
            {
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        string dir = Path.GetDirectoryName(sfd.FileName);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            Directory.CreateDirectory(dir);
                        if (File.Exists(sfd.FileName)) File.Delete(sfd.FileName);
                        File.Move(_tmpPath, sfd.FileName);
                        RevealInExplorer(sfd.FileName);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Не удалось сохранить видео: " + ex.Message,
                            "Screens — видео", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
            Clipper.Terminate();
        }

        private static void RevealInExplorer(string path)
        {
            try
            {
                Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch
            {
                try { Process.Start(Path.GetDirectoryName(path)); } catch { }
            }
        }

        private void ShowEncodeError(int code)
        {
            MessageBox.Show("Ошибка кодирования видео (ffmpeg, код " + code + ").\n\n" + StderrTail(),
                "Screens — видео", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Clipper.Terminate();
        }

        private void ShowFatal(Exception ex)
        {
            MessageBox.Show("Не удалось начать запись видео: " + ex.Message + ".\n\n" + StderrTail(),
                "Screens — видео", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Clipper.Terminate();
        }

        public static string FindFfmpeg()
        {
            try
            {
                string local = Path.Combine(Application.StartupPath, "ffmpeg.exe");
                if (File.Exists(local)) return local;
            }
            catch { }

            try
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                foreach (var dir in path.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    try
                    {
                        string candidate = Path.Combine(dir.Trim(), "ffmpeg.exe");
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch { }
                }
            }
            catch { }

            return null;
        }

        private static float GetMonitorScale(Point pt)
        {
            try
            {
                IntPtr hmonitor = MonitorFromPoint(new POINT { X = pt.X, Y = pt.Y }, MONITOR_DEFAULTTONEAREST);
                uint dpiX, dpiY;
                if (hmonitor != IntPtr.Zero &&
                    GetDpiForMonitor(hmonitor, MDT_EFFECTIVE_DPI, out dpiX, out dpiY) == 0 && dpiX > 0)
                    return dpiX / 96f;
            }
            catch { }

            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                    return g.DpiX / 96f;
            }
            catch { }

            return 1f;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
    }
}
