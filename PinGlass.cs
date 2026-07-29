using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("PinGlass")]
[assembly: AssemblyDescription("Lightweight click-through image overlay for Windows")]
[assembly: AssemblyCompany("dhujsi")]
[assembly: AssemblyProduct("PinGlass")]
[assembly: AssemblyCopyright("Copyright (c) 2026 dhujsi")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace PinGlass
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            NativeMethods.EnableBestDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length == 1 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
                return SelfTest.Run();

            Application.Run(new PinGlassContext(args));
            return 0;
        }
    }

    internal sealed class PinGlassContext : ApplicationContext
    {
        private readonly OverlayForm overlay;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem lockItem;
        private readonly ToolStripMenuItem unlockItem;
        private readonly Timer saveTimer;
        private Timer startupTimer;
        private bool exiting;

        public PinGlassContext(string[] args)
        {
            SettingsData saved = SettingsStore.Load();
            overlay = new OverlayForm(saved);
            overlay.StateChanged += OverlayStateChanged;

            ContextMenuStrip menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem();
            statusItem.Enabled = false;
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());

            unlockItem = new ToolStripMenuItem("解锁并编辑", null, delegate { UnlockOverlay(); });
            lockItem = new ToolStripMenuItem("锁定并让鼠标穿透", null, delegate { LockOverlay(); });
            menu.Items.Add(unlockItem);
            menu.Items.Add(lockItem);
            menu.Items.Add(new ToolStripMenuItem("打开 / 更换图片...", null, delegate { ChooseImage(); }));
            menu.Items.Add(new ToolStripMenuItem("图片显示设置...", null, delegate { ShowSettings(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("使用帮助", null, delegate { ShowHelp(); }));
            menu.Items.Add(new ToolStripMenuItem("退出 PinGlass", null, delegate { ExitPinGlass(); }));

            tray = new NotifyIcon();
            tray.Icon = SystemIcons.Application;
            tray.Text = "PinGlass 图片贴纸";
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate
            {
                if (overlay.IsLocked)
                    UnlockOverlay();
                else
                    LockOverlay();
            };

            saveTimer = new Timer();
            saveTimer.Interval = 350;
            saveTimer.Tick += delegate
            {
                saveTimer.Stop();
                if (!exiting)
                    SettingsStore.Save(overlay.CaptureSettings());
            };

            string requestedPath = FindCommandLineImage(args);
            bool loaded = false;
            if (!string.IsNullOrEmpty(requestedPath))
            {
                loaded = LoadImage(requestedPath, !saved.HasBounds);
                if (loaded)
                    overlay.SetLocked(false);
            }
            else if (!string.IsNullOrEmpty(saved.ImagePath) && File.Exists(saved.ImagePath))
            {
                loaded = LoadImage(saved.ImagePath, !saved.HasBounds);
                if (loaded)
                    overlay.SetLocked(saved.Locked);
            }

            if (loaded)
            {
                overlay.Show();
                overlay.RefreshLayer();
                if (!overlay.IsLocked)
                    ShowEditTip();
            }
            else
            {
                UpdateMenu();
                BeginInvokeChooseImage();
            }
        }

        private void BeginInvokeChooseImage()
        {
            startupTimer = new Timer();
            startupTimer.Interval = 50;
            startupTimer.Tick += delegate
            {
                startupTimer.Stop();
                startupTimer.Dispose();
                startupTimer = null;
                ChooseImage();
            };
            startupTimer.Start();
        }

        private static string FindCommandLineImage(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (!args[i].StartsWith("--", StringComparison.Ordinal) && File.Exists(args[i]))
                    return Path.GetFullPath(args[i]);
            }
            return null;
        }

        private bool LoadImage(string path, bool resetBounds)
        {
            string error;
            if (!overlay.LoadImage(path, resetBounds, out error))
            {
                MessageBox.Show(error, "PinGlass 无法打开图片", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            if (!overlay.Visible)
                overlay.Show();
            overlay.RefreshLayer();
            UpdateMenu();
            SaveState();
            return true;
        }

        private void ChooseImage()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "选择要贴在屏幕上的图片";
                dialog.Filter = "常用图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.ico|所有文件|*.*";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                if (!string.IsNullOrEmpty(overlay.ImagePath))
                {
                    try { dialog.InitialDirectory = Path.GetDirectoryName(overlay.ImagePath); }
                    catch { }
                }

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    UpdateMenu();
                    return;
                }

                bool firstImage = !overlay.HasImage;
                if (LoadImage(dialog.FileName, firstImage))
                {
                    overlay.SetLocked(false);
                    overlay.Show();
                    overlay.Activate();
                    ShowEditTip();
                }
            }
        }

        private void ShowSettings()
        {
            if (!overlay.HasImage)
            {
                ChooseImage();
                return;
            }

            using (AppearanceDialog dialog = new AppearanceDialog(overlay))
                dialog.ShowDialog();

            SaveState();
        }

        private void UnlockOverlay()
        {
            if (!overlay.HasImage)
            {
                ChooseImage();
                return;
            }
            overlay.SetLocked(false);
            overlay.Show();
            overlay.Activate();
            ShowEditTip();
        }

        private void LockOverlay()
        {
            if (!overlay.HasImage)
                return;
            overlay.SetLocked(true);
            tray.ShowBalloonTip(2500, "PinGlass 已锁定", "现在所有鼠标操作都会穿透图片。右键托盘图标可解锁或退出。", ToolTipIcon.Info);
        }

        private void OverlayStateChanged(object sender, EventArgs e)
        {
            UpdateMenu();
            SaveState();
        }

        private void UpdateMenu()
        {
            if (!overlay.HasImage)
                statusItem.Text = "● 尚未打开图片";
            else if (overlay.IsLocked)
                statusItem.Text = "● 已锁定 · 鼠标穿透";
            else
                statusItem.Text = "● 编辑中 · 右键图片锁定";

            unlockItem.Enabled = overlay.HasImage && overlay.IsLocked;
            lockItem.Enabled = overlay.HasImage && !overlay.IsLocked;
        }

        private void ShowEditTip()
        {
            tray.ShowBalloonTip(2500, "PinGlass 编辑模式", "拖动图片移动，拖动蓝色边框缩放；在图片上点右键即可锁定。", ToolTipIcon.Info);
        }

        private static void ShowHelp()
        {
            string text =
                "编辑模式\r\n" +
                "• 拖动图片：移动位置\r\n" +
                "• 拖动蓝色边缘或四角：调整大小\r\n" +
                "• 把图片文件拖到贴图上：更换图片\r\n" +
                "• 在图片上点右键：锁定并开启鼠标穿透\r\n\r\n" +
                "锁定后请右键任务栏通知区域中的 PinGlass 图标来解锁、更换图片或退出。\r\n" +
                "“图片显示设置”里可以调节整体透明度，并按亮度把白底或黑底变透明。";
            MessageBox.Show(text, "PinGlass 使用帮助", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void SaveState()
        {
            if (!exiting)
            {
                saveTimer.Stop();
                saveTimer.Start();
            }
        }

        private void ExitPinGlass()
        {
            if (exiting)
                return;
            exiting = true;
            SettingsStore.Save(overlay.CaptureSettings());
            tray.Visible = false;
            overlay.AllowClose = true;
            overlay.Close();
            ExitThread();
        }

        protected override void ExitThreadCore()
        {
            tray.Visible = false;
            if (startupTimer != null)
            {
                startupTimer.Stop();
                startupTimer.Dispose();
                startupTimer = null;
            }
            saveTimer.Dispose();
            tray.Dispose();
            overlay.Dispose();
            base.ExitThreadCore();
        }
    }

    internal sealed class OverlayForm : Form
    {
        private Bitmap originalImage;
        private Bitmap processedImage;
        private string imagePath;
        private bool locked;
        private int globalOpacity;
        private bool brightnessEnabled;
        private int brightnessStrength;
        private bool darkBecomesTransparent;
        private bool rendering;

        public event EventHandler StateChanged;

        public OverlayForm(SettingsData settings)
        {
            Text = "PinGlass";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(64, 64);
            AutoScaleMode = AutoScaleMode.None;
            AllowDrop = true;
            DoubleBuffered = false;

            globalOpacity = Clamp(settings.GlobalOpacity, 5, 100);
            brightnessEnabled = settings.BrightnessEnabled;
            brightnessStrength = Clamp(settings.BrightnessStrength, 0, 100);
            darkBecomesTransparent = settings.DarkBecomesTransparent;
            locked = settings.Locked;

            if (settings.HasBounds)
                Bounds = EnsureVisible(settings.Bounds);
            else
                Bounds = new Rectangle(100, 100, 420, 300);

            DragEnter += OverlayDragEnter;
            DragDrop += OverlayDragDrop;
        }

        public bool AllowClose { get; set; }
        public bool HasImage { get { return originalImage != null; } }
        public bool IsLocked { get { return locked; } }
        public string ImagePath { get { return imagePath; } }
        public int GlobalOpacity { get { return globalOpacity; } }
        public bool BrightnessEnabled { get { return brightnessEnabled; } }
        public int BrightnessStrength { get { return brightnessStrength; } }
        public bool DarkBecomesTransparent { get { return darkBecomesTransparent; } }
        public bool LastLayerRenderSucceeded { get; private set; }

        protected override bool ShowWithoutActivation { get { return locked; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW;
                if (locked)
                    cp.ExStyle |= NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public bool LoadImage(string path, bool resetBounds, out string error)
        {
            error = null;
            Bitmap loaded = null;
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image source = Image.FromStream(stream, true, true))
                {
                    ApplyExifOrientation(source);
                    loaded = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
                    loaded.SetResolution(SafeDpi(source.HorizontalResolution), SafeDpi(source.VerticalResolution));
                    using (Graphics graphics = Graphics.FromImage(loaded))
                    {
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        graphics.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height));
                    }
                }

                if (loaded.Width <= 0 || loaded.Height <= 0)
                    throw new InvalidDataException("图片尺寸无效。");
            }
            catch (Exception ex)
            {
                if (loaded != null)
                    loaded.Dispose();
                error = "无法读取该图片：\r\n" + ex.Message;
                return false;
            }

            DisposeImages();
            originalImage = loaded;
            imagePath = Path.GetFullPath(path);
            RebuildProcessedImage();

            if (resetBounds)
                SetInitialBounds(loaded.Size);

            RefreshLayer();
            OnStateChanged();
            return true;
        }

        public void SetAppearance(int opacity, bool enableBrightness, int strength, bool darkTransparent)
        {
            opacity = Clamp(opacity, 5, 100);
            strength = Clamp(strength, 0, 100);
            bool rebuild = brightnessEnabled != enableBrightness ||
                           brightnessStrength != strength ||
                           darkBecomesTransparent != darkTransparent;

            globalOpacity = opacity;
            brightnessEnabled = enableBrightness;
            brightnessStrength = strength;
            darkBecomesTransparent = darkTransparent;

            if (rebuild)
                RebuildProcessedImage();
            RefreshLayer();
            OnStateChanged();
        }

        public void SetLocked(bool value)
        {
            if (locked == value)
            {
                RefreshLayer();
                return;
            }

            locked = value;
            if (IsHandleCreated)
                ApplyInteractionStyle();
            RefreshLayer();
            OnStateChanged();
        }

        public SettingsData CaptureSettings()
        {
            SettingsData data = new SettingsData();
            data.ImagePath = imagePath;
            data.Bounds = Bounds;
            data.HasBounds = HasImage;
            data.Locked = locked;
            data.GlobalOpacity = globalOpacity;
            data.BrightnessEnabled = brightnessEnabled;
            data.BrightnessStrength = brightnessStrength;
            data.DarkBecomesTransparent = darkBecomesTransparent;
            return data;
        }

        public void RefreshLayer()
        {
            if (!IsHandleCreated || !Visible || processedImage == null || rendering)
                return;

            int width = Math.Max(1, ClientSize.Width);
            int height = Math.Max(1, ClientSize.Height);
            rendering = true;
            Bitmap surface = null;
            IntPtr screenDc = IntPtr.Zero;
            IntPtr memoryDc = IntPtr.Zero;
            IntPtr bitmapHandle = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;

            try
            {
                surface = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                using (Graphics graphics = Graphics.FromImage(surface))
                {
                    graphics.Clear(Color.Transparent);
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    graphics.CompositingQuality = CompositingQuality.HighQuality;
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.SmoothingMode = SmoothingMode.HighQuality;
                    Rectangle destination = FitRectangle(processedImage.Size, new Rectangle(0, 0, width, height));
                    using (ImageAttributes attributes = new ImageAttributes())
                    {
                        ColorMatrix opacityMatrix = new ColorMatrix();
                        opacityMatrix.Matrix33 = globalOpacity / 100f;
                        attributes.SetColorMatrix(opacityMatrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                        graphics.DrawImage(processedImage, destination, 0, 0, processedImage.Width, processedImage.Height,
                            GraphicsUnit.Pixel, attributes);
                    }

                    if (!locked)
                        DrawEditFrame(graphics, width, height);
                }

                screenDc = NativeMethods.GetDC(IntPtr.Zero);
                memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
                bitmapHandle = surface.GetHbitmap(Color.FromArgb(0));
                oldBitmap = NativeMethods.SelectObject(memoryDc, bitmapHandle);

                NativeMethods.SIZE size = new NativeMethods.SIZE(width, height);
                NativeMethods.POINT source = new NativeMethods.POINT(0, 0);
                NativeMethods.POINT destinationPoint = new NativeMethods.POINT(Left, Top);
                NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
                blend.BlendOp = NativeMethods.AC_SRC_OVER;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = NativeMethods.AC_SRC_ALPHA;

                LastLayerRenderSucceeded = NativeMethods.UpdateLayeredWindow(Handle, screenDc, ref destinationPoint, ref size,
                    memoryDc, ref source, 0, ref blend, NativeMethods.ULW_ALPHA);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero && memoryDc != IntPtr.Zero)
                    NativeMethods.SelectObject(memoryDc, oldBitmap);
                if (bitmapHandle != IntPtr.Zero)
                    NativeMethods.DeleteObject(bitmapHandle);
                if (memoryDc != IntPtr.Zero)
                    NativeMethods.DeleteDC(memoryDc);
                if (screenDc != IntPtr.Zero)
                    NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
                if (surface != null)
                    surface.Dispose();
                rendering = false;
            }
        }

        private static void DrawEditFrame(Graphics graphics, int width, int height)
        {
            graphics.CompositingMode = CompositingMode.SourceOver;
            using (Pen shadow = new Pen(Color.FromArgb(210, 0, 0, 0), 5f))
            using (Pen border = new Pen(Color.FromArgb(255, 40, 190, 255), 2f))
            using (Brush handle = new SolidBrush(Color.FromArgb(255, 40, 190, 255)))
            {
                Rectangle rect = new Rectangle(3, 3, Math.Max(1, width - 7), Math.Max(1, height - 7));
                graphics.DrawRectangle(shadow, rect);
                graphics.DrawRectangle(border, rect);

                int s = 9;
                int half = s / 2;
                Point[] points = new Point[]
                {
                    new Point(4, 4), new Point(width / 2, 4), new Point(width - 5, 4),
                    new Point(4, height / 2), new Point(width - 5, height / 2),
                    new Point(4, height - 5), new Point(width / 2, height - 5), new Point(width - 5, height - 5)
                };
                for (int i = 0; i < points.Length; i++)
                    graphics.FillRectangle(handle, points[i].X - half, points[i].Y - half, s, s);
            }
        }

        private void RebuildProcessedImage()
        {
            if (processedImage != null)
            {
                processedImage.Dispose();
                processedImage = null;
            }
            if (originalImage != null)
                processedImage = ImageProcessor.ApplyBrightnessAlpha(originalImage, brightnessEnabled,
                    brightnessStrength, darkBecomesTransparent);
        }

        private void SetInitialBounds(Size imageSize)
        {
            Screen screen = Screen.FromPoint(Cursor.Position);
            Rectangle work = screen.WorkingArea;
            double scale = Math.Min(1.0, Math.Min(work.Width * 0.62 / imageSize.Width, work.Height * 0.62 / imageSize.Height));
            int width = Math.Max(96, (int)Math.Round(imageSize.Width * scale));
            int height = Math.Max(96, (int)Math.Round(imageSize.Height * scale));
            width = Math.Min(width, work.Width);
            height = Math.Min(height, work.Height);
            Bounds = new Rectangle(work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2, width, height);
        }

        private void ApplyInteractionStyle()
        {
            long style = NativeMethods.GetWindowLongPtrSafe(Handle, NativeMethods.GWL_EXSTYLE).ToInt64();
            style |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW;
            if (locked)
                style |= NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE;
            else
                style &= ~(long)(NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE);

            NativeMethods.SetWindowLongPtrSafe(Handle, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
            NativeMethods.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyInteractionStyle();
            RefreshLayer();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            RefreshLayer();
            OnStateChanged();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            OnStateChanged();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // UpdateLayeredWindow paints the complete surface.
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == NativeMethods.WM_NCHITTEST)
            {
                if (locked)
                {
                    message.Result = new IntPtr(NativeMethods.HTTRANSPARENT);
                    return;
                }

                int packed = message.LParam.ToInt32();
                Point screenPoint = new Point((short)(packed & 0xffff), (short)((packed >> 16) & 0xffff));
                Point point = PointToClient(screenPoint);
                message.Result = new IntPtr(HitTest(point));
                return;
            }

            if (!locked && (message.Msg == NativeMethods.WM_RBUTTONUP || message.Msg == NativeMethods.WM_NCRBUTTONUP))
            {
                BeginInvoke((MethodInvoker)delegate { SetLocked(true); });
                return;
            }

            if (message.Msg == NativeMethods.WM_ERASEBKGND)
            {
                message.Result = new IntPtr(1);
                return;
            }

            base.WndProc(ref message);
        }

        private int HitTest(Point point)
        {
            int edge = 12;
            bool left = point.X < edge;
            bool right = point.X >= ClientSize.Width - edge;
            bool top = point.Y < edge;
            bool bottom = point.Y >= ClientSize.Height - edge;

            if (left && top) return NativeMethods.HTTOPLEFT;
            if (right && top) return NativeMethods.HTTOPRIGHT;
            if (left && bottom) return NativeMethods.HTBOTTOMLEFT;
            if (right && bottom) return NativeMethods.HTBOTTOMRIGHT;
            if (left) return NativeMethods.HTLEFT;
            if (right) return NativeMethods.HTRIGHT;
            if (top) return NativeMethods.HTTOP;
            if (bottom) return NativeMethods.HTBOTTOM;
            return NativeMethods.HTCAPTION;
        }

        private void OverlayDragEnter(object sender, DragEventArgs e)
        {
            if (locked || !e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.None;
                return;
            }
            e.Effect = DragDropEffects.Copy;
        }

        private void OverlayDragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0)
                return;

            string error;
            if (!LoadImage(files[0], false, out error))
                MessageBox.Show(error, "PinGlass 无法打开图片", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                DisposeImages();
            base.Dispose(disposing);
        }

        private void DisposeImages()
        {
            if (originalImage != null)
            {
                originalImage.Dispose();
                originalImage = null;
            }
            if (processedImage != null)
            {
                processedImage.Dispose();
                processedImage = null;
            }
        }

        private void OnStateChanged()
        {
            EventHandler handler = StateChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        private static Rectangle FitRectangle(Size source, Rectangle target)
        {
            double scale = Math.Min((double)target.Width / source.Width, (double)target.Height / source.Height);
            int width = Math.Max(1, (int)Math.Round(source.Width * scale));
            int height = Math.Max(1, (int)Math.Round(source.Height * scale));
            return new Rectangle(target.Left + (target.Width - width) / 2,
                target.Top + (target.Height - height) / 2, width, height);
        }

        private static Rectangle EnsureVisible(Rectangle bounds)
        {
            if (bounds.Width < 64 || bounds.Height < 64)
                return new Rectangle(100, 100, 420, 300);

            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                Rectangle intersection = Rectangle.Intersect(bounds, screens[i].WorkingArea);
                if (intersection.Width >= 40 && intersection.Height >= 40)
                    return bounds;
            }

            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            int width = Math.Min(bounds.Width, work.Width);
            int height = Math.Min(bounds.Height, work.Height);
            return new Rectangle(work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2, width, height);
        }

        private static void ApplyExifOrientation(Image image)
        {
            const int orientationId = 0x0112;
            try
            {
                if (Array.IndexOf(image.PropertyIdList, orientationId) < 0)
                    return;
                int value = image.GetPropertyItem(orientationId).Value[0];
                RotateFlipType action = RotateFlipType.RotateNoneFlipNone;
                switch (value)
                {
                    case 2: action = RotateFlipType.RotateNoneFlipX; break;
                    case 3: action = RotateFlipType.Rotate180FlipNone; break;
                    case 4: action = RotateFlipType.Rotate180FlipX; break;
                    case 5: action = RotateFlipType.Rotate90FlipX; break;
                    case 6: action = RotateFlipType.Rotate90FlipNone; break;
                    case 7: action = RotateFlipType.Rotate270FlipX; break;
                    case 8: action = RotateFlipType.Rotate270FlipNone; break;
                }
                if (action != RotateFlipType.RotateNoneFlipNone)
                    image.RotateFlip(action);
                image.RemovePropertyItem(orientationId);
            }
            catch { }
        }

        private static float SafeDpi(float value)
        {
            return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value) ? value : 96f;
        }

        private static int Clamp(int value, int minimum, int maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }

    internal sealed class AppearanceDialog : Form
    {
        private readonly OverlayForm overlay;
        private readonly int originalOpacity;
        private readonly bool originalEnabled;
        private readonly int originalStrength;
        private readonly bool originalDark;
        private readonly TrackBar opacityTrack;
        private readonly TrackBar strengthTrack;
        private readonly CheckBox enableCheck;
        private readonly ComboBox modeCombo;
        private readonly Label opacityValue;
        private readonly Label strengthValue;
        private bool accepted;

        public AppearanceDialog(OverlayForm target)
        {
            overlay = target;
            originalOpacity = target.GlobalOpacity;
            originalEnabled = target.BrightnessEnabled;
            originalStrength = target.BrightnessStrength;
            originalDark = target.DarkBecomesTransparent;

            Text = "PinGlass 图片显示设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            ClientSize = new Size(470, 338);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            Label opacityLabel = NewLabel("整体透明度", 22, 20, 120, 24);
            Controls.Add(opacityLabel);
            opacityTrack = NewTrack(22, 49, 365, 45, 5, 100, target.GlobalOpacity, 10);
            opacityTrack.ValueChanged += ValueChanged;
            Controls.Add(opacityTrack);
            opacityValue = NewLabel(target.GlobalOpacity + "%", 396, 54, 55, 24);
            Controls.Add(opacityValue);

            enableCheck = new CheckBox();
            enableCheck.Text = "启用亮度转透明度";
            enableCheck.SetBounds(22, 105, 200, 27);
            enableCheck.Checked = target.BrightnessEnabled;
            enableCheck.CheckedChanged += ValueChanged;
            Controls.Add(enableCheck);

            Label modeLabel = NewLabel("转换方式", 22, 148, 90, 24);
            Controls.Add(modeLabel);
            modeCombo = new ComboBox();
            modeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            modeCombo.Items.Add("越亮越透明（适合去白底）");
            modeCombo.Items.Add("越暗越透明（适合去黑底）");
            modeCombo.SelectedIndex = target.DarkBecomesTransparent ? 1 : 0;
            modeCombo.SetBounds(120, 145, 290, 28);
            modeCombo.SelectedIndexChanged += ValueChanged;
            Controls.Add(modeCombo);

            Label strengthLabel = NewLabel("转换强度", 22, 190, 90, 24);
            Controls.Add(strengthLabel);
            strengthTrack = NewTrack(115, 181, 272, 45, 0, 100, target.BrightnessStrength, 10);
            strengthTrack.ValueChanged += ValueChanged;
            Controls.Add(strengthTrack);
            strengthValue = NewLabel(target.BrightnessStrength + "%", 396, 190, 55, 24);
            Controls.Add(strengthValue);

            Label note = NewLabel("转换会保留 PNG 原有透明度。100% 时，纯白或纯黑像素会完全透明。", 22, 238, 425, 42);
            note.ForeColor = Color.DimGray;
            Controls.Add(note);

            Button ok = new Button();
            ok.Text = "确定";
            ok.SetBounds(278, 292, 82, 32);
            ok.Click += delegate { accepted = true; DialogResult = DialogResult.OK; Close(); };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(369, 292, 82, 32);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            UpdateEnabledState();
        }

        private void ValueChanged(object sender, EventArgs e)
        {
            UpdateEnabledState();
            opacityValue.Text = opacityTrack.Value + "%";
            strengthValue.Text = strengthTrack.Value + "%";
            overlay.SetAppearance(opacityTrack.Value, enableCheck.Checked, strengthTrack.Value, modeCombo.SelectedIndex == 1);
        }

        private void UpdateEnabledState()
        {
            modeCombo.Enabled = enableCheck.Checked;
            strengthTrack.Enabled = enableCheck.Checked;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!accepted)
                overlay.SetAppearance(originalOpacity, originalEnabled, originalStrength, originalDark);
            base.OnFormClosing(e);
        }

        private static Label NewLabel(string text, int x, int y, int width, int height)
        {
            Label label = new Label();
            label.Text = text;
            label.SetBounds(x, y, width, height);
            return label;
        }

        private static TrackBar NewTrack(int x, int y, int width, int height, int minimum, int maximum, int value, int frequency)
        {
            TrackBar track = new TrackBar();
            track.SetBounds(x, y, width, height);
            track.Minimum = minimum;
            track.Maximum = maximum;
            track.Value = Math.Max(minimum, Math.Min(maximum, value));
            track.TickFrequency = frequency;
            return track;
        }
    }

    internal static class ImageProcessor
    {
        public static Bitmap ApplyBrightnessAlpha(Bitmap source, bool enabled, int strength, bool darkBecomesTransparent)
        {
            Rectangle area = new Rectangle(0, 0, source.Width, source.Height);
            Bitmap result = source.Clone(area, PixelFormat.Format32bppArgb);
            if (!enabled || strength <= 0)
                return result;

            strength = Math.Max(0, Math.Min(100, strength));
            BitmapData data = result.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                byte[] pixels = new byte[stride * result.Height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                for (int y = 0; y < result.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < result.Width; x++)
                    {
                        int index = row + x * 4;
                        int blue = pixels[index];
                        int green = pixels[index + 1];
                        int red = pixels[index + 2];
                        int alpha = pixels[index + 3];
                        int luminance = (54 * red + 183 * green + 19 * blue + 128) >> 8;
                        int mappedBrightness = darkBecomesTransparent ? 255 - luminance : luminance;
                        int reduction = (strength * mappedBrightness + 50) / 100;
                        pixels[index + 3] = (byte)((alpha * (255 - reduction) + 127) / 255);
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally
            {
                result.UnlockBits(data);
            }
            return result;
        }
    }

    internal sealed class SettingsData
    {
        public string ImagePath;
        public Rectangle Bounds;
        public bool HasBounds;
        public bool Locked;
        public int GlobalOpacity = 100;
        public bool BrightnessEnabled;
        public int BrightnessStrength = 100;
        public bool DarkBecomesTransparent;
    }

    internal static class SettingsStore
    {
        private static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PinGlass");
        private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.ini");

        public static SettingsData Load()
        {
            SettingsData data = new SettingsData();
            try
            {
                if (!File.Exists(FilePath))
                    return data;

                Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    int separator = lines[i].IndexOf('=');
                    if (separator > 0)
                        values[lines[i].Substring(0, separator)] = lines[i].Substring(separator + 1);
                }

                string encodedPath;
                if (values.TryGetValue("ImagePathBase64", out encodedPath) && encodedPath.Length > 0)
                    data.ImagePath = Encoding.UTF8.GetString(Convert.FromBase64String(encodedPath));

                int x, y, width, height;
                if (TryInt(values, "X", out x) && TryInt(values, "Y", out y) &&
                    TryInt(values, "Width", out width) && TryInt(values, "Height", out height))
                {
                    data.Bounds = new Rectangle(x, y, width, height);
                    data.HasBounds = width >= 64 && height >= 64;
                }

                data.Locked = GetBool(values, "Locked", false);
                data.GlobalOpacity = GetInt(values, "GlobalOpacity", 100);
                data.BrightnessEnabled = GetBool(values, "BrightnessEnabled", false);
                data.BrightnessStrength = GetInt(values, "BrightnessStrength", 100);
                data.DarkBecomesTransparent = GetBool(values, "DarkBecomesTransparent", false);
            }
            catch
            {
                return new SettingsData();
            }
            return data;
        }

        public static void Save(SettingsData data)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                string encodedPath = string.IsNullOrEmpty(data.ImagePath)
                    ? string.Empty
                    : Convert.ToBase64String(Encoding.UTF8.GetBytes(data.ImagePath));
                string[] lines = new string[]
                {
                    "ImagePathBase64=" + encodedPath,
                    "X=" + data.Bounds.X,
                    "Y=" + data.Bounds.Y,
                    "Width=" + data.Bounds.Width,
                    "Height=" + data.Bounds.Height,
                    "Locked=" + data.Locked,
                    "GlobalOpacity=" + data.GlobalOpacity,
                    "BrightnessEnabled=" + data.BrightnessEnabled,
                    "BrightnessStrength=" + data.BrightnessStrength,
                    "DarkBecomesTransparent=" + data.DarkBecomesTransparent
                };
                File.WriteAllLines(FilePath, lines, Encoding.UTF8);
            }
            catch
            {
                // The overlay remains usable even when settings cannot be persisted.
            }
        }

        private static bool TryInt(Dictionary<string, string> values, string key, out int value)
        {
            string text;
            value = 0;
            return values.TryGetValue(key, out text) && int.TryParse(text, out value);
        }

        private static int GetInt(Dictionary<string, string> values, string key, int fallback)
        {
            int value;
            return TryInt(values, key, out value) ? value : fallback;
        }

        private static bool GetBool(Dictionary<string, string> values, string key, bool fallback)
        {
            string text;
            bool value;
            return values.TryGetValue(key, out text) && bool.TryParse(text, out value) ? value : fallback;
        }
    }

    internal static class SelfTest
    {
        public static int Run()
        {
            string temporaryImage = null;
            OverlayForm overlay = null;
            try
            {
                using (Bitmap sample = new Bitmap(2, 1, PixelFormat.Format32bppArgb))
                {
                    sample.SetPixel(0, 0, Color.FromArgb(255, 0, 0, 0));
                    sample.SetPixel(1, 0, Color.FromArgb(255, 255, 255, 255));
                    using (Bitmap result = ImageProcessor.ApplyBrightnessAlpha(sample, true, 100, false))
                    {
                        if (result.GetPixel(0, 0).A != 255 || result.GetPixel(1, 0).A != 0)
                            return 2;
                    }
                    using (Bitmap result = ImageProcessor.ApplyBrightnessAlpha(sample, true, 100, true))
                    {
                        if (result.GetPixel(0, 0).A != 0 || result.GetPixel(1, 0).A != 255)
                            return 3;
                    }
                }

                temporaryImage = Path.Combine(Path.GetTempPath(), "PinGlass-self-test-" + Guid.NewGuid().ToString("N") + ".png");
                using (Bitmap sample = new Bitmap(16, 16, PixelFormat.Format32bppArgb))
                using (Graphics graphics = Graphics.FromImage(sample))
                {
                    graphics.Clear(Color.FromArgb(210, 30, 170, 240));
                    sample.Save(temporaryImage, ImageFormat.Png);
                }

                SettingsData settings = new SettingsData();
                settings.Bounds = new Rectangle(100, 100, 128, 128);
                settings.HasBounds = true;
                settings.Locked = false;
                overlay = new OverlayForm(settings);
                string error;
                if (!overlay.LoadImage(temporaryImage, false, out error))
                    return 4;
                overlay.Show();
                Application.DoEvents();
                overlay.RefreshLayer();
                Application.DoEvents();
                if (!overlay.LastLayerRenderSucceeded)
                    return 5;

                long unlockedStyle = NativeMethods.GetWindowLongPtrSafe(overlay.Handle, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((unlockedStyle & NativeMethods.WS_EX_TRANSPARENT) != 0)
                    return 6;

                overlay.SetLocked(true);
                Application.DoEvents();
                long lockedStyle = NativeMethods.GetWindowLongPtrSafe(overlay.Handle, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((lockedStyle & NativeMethods.WS_EX_TRANSPARENT) == 0 ||
                    (lockedStyle & NativeMethods.WS_EX_NOACTIVATE) == 0)
                    return 7;

                overlay.SetLocked(false);
                Application.DoEvents();
                long restoredStyle = NativeMethods.GetWindowLongPtrSafe(overlay.Handle, NativeMethods.GWL_EXSTYLE).ToInt64();
                if ((restoredStyle & NativeMethods.WS_EX_TRANSPARENT) != 0)
                    return 8;
                return 0;
            }
            catch
            {
                return 1;
            }
            finally
            {
                if (overlay != null)
                {
                    overlay.AllowClose = true;
                    overlay.Close();
                    overlay.Dispose();
                }
                if (!string.IsNullOrEmpty(temporaryImage))
                {
                    try { File.Delete(temporaryImage); }
                    catch { }
                }
            }
        }
    }

    internal static class NativeMethods
    {
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int GWL_EXSTYLE = -20;

        public const int WM_NCHITTEST = 0x0084;
        public const int WM_ERASEBKGND = 0x0014;
        public const int WM_RBUTTONUP = 0x0205;
        public const int WM_NCRBUTTONUP = 0x00A5;
        public const int HTTRANSPARENT = -1;
        public const int HTCAPTION = 2;
        public const int HTLEFT = 10;
        public const int HTRIGHT = 11;
        public const int HTTOP = 12;
        public const int HTTOPLEFT = 13;
        public const int HTTOPRIGHT = 14;
        public const int HTBOTTOM = 15;
        public const int HTBOTTOMLEFT = 16;
        public const int HTBOTTOMRIGHT = 17;

        public const int SWP_NOSIZE = 0x0001;
        public const int SWP_NOMOVE = 0x0002;
        public const int SWP_NOZORDER = 0x0004;
        public const int SWP_NOACTIVATE = 0x0010;
        public const int SWP_FRAMECHANGED = 0x0020;

        public const byte AC_SRC_OVER = 0;
        public const byte AC_SRC_ALPHA = 1;
        public const int ULW_ALPHA = 2;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int Width;
            public int Height;
            public SIZE(int width, int height) { Width = width; Height = height; }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        public static void EnableBestDpiAwareness()
        {
            try
            {
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                    return;
            }
            catch { }
            try { SetProcessDPIAware(); }
            catch { }
        }

        public static IntPtr GetWindowLongPtrSafe(IntPtr handle, int index)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(handle, index) : new IntPtr(GetWindowLong32(handle, index));
        }

        public static IntPtr SetWindowLongPtrSafe(IntPtr handle, int index, IntPtr value)
        {
            return IntPtr.Size == 8 ? SetWindowLongPtr64(handle, index, value) : new IntPtr(SetWindowLong32(handle, index, value.ToInt32()));
        }

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr handle, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr handle, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr handle, int index, int value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr handle, int index, IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, int flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetDC(IntPtr handle);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr handle, IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr dc, IntPtr value);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr handle, IntPtr destinationDc,
            ref POINT destinationPoint, ref SIZE size, IntPtr sourceDc, ref POINT sourcePoint,
            int colorKey, ref BLENDFUNCTION blend, int flags);
    }
}
