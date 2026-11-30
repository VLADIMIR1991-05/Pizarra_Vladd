// Cámara web encima de la pantalla: una ventanita que se mueve y se redimensiona y sale en el vídeo.
// También permite grabar una sola ventana en lugar del monitor completo.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Pizarra
{
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void a00(); void a01(); void a02(); void a03(); void a04(); void a05(); void a06(); void a07(); void a08();
        void a09(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17();
        void SetUINT32([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, int value);
        void SetUINT64([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, long value);
        void a20();
        void SetGUID([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, [In, MarshalAs(UnmanagedType.LPStruct)] Guid value);
    }

    // IMFAttributes (30 métodos) seguido de los propios de IMFActivate.
    [ComImport, Guid("7FEE9E9A-4A89-47a6-899C-B6A53A70FB67"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFActivate
    {
        void a00(); void a01(); void a02(); void a03(); void a04(); void a05(); void a06(); void a07(); void a08(); void a09();
        void GetAllocatedString([In, MarshalAs(UnmanagedType.LPStruct)] Guid key, out IntPtr value, out int length);
        void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19();
        void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29();
        void ActivateObject([In, MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        void ShutdownObject();
        void DetachObject();
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        void GetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] out bool selected);
        void SetStreamSelection(int stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
        void GetNativeMediaType(int stream, int index, out IMFMediaType type);
        void GetCurrentMediaType(int stream, out IMFMediaType type);
        void SetCurrentMediaType(int stream, IntPtr reserved, IMFMediaType type);
        void SetCurrentPosition(IntPtr guidFormat, IntPtr position);
        void ReadSample(int stream, int controlFlags, out int actualStream, out int streamFlags, out long timestamp, out IMFSample sample);
    }

    [ComImport, Guid("7DC9D5F9-9ED9-44ec-9BBF-0600BB589FBB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMF2DBuffer
    {
        void Lock2D(out IntPtr scanline0, out int pitch);
        void Unlock2D();
    }

    static class Cam
    {
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFCreateAttributes(out IMFAttributes attributes, int size);
        [DllImport("mf.dll", PreserveSig = false)] public static extern void MFEnumDeviceSources(IMFAttributes attributes, out IntPtr activates, out int count);
        [DllImport("mfreadwrite.dll", PreserveSig = false)] public static extern void MFCreateSourceReaderFromMediaSource([MarshalAs(UnmanagedType.IUnknown)] object source, IMFAttributes attributes, out IMFSourceReader reader);

        public static readonly Guid SourceType = new Guid("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
        public static readonly Guid VideoCapture = new Guid("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
        public static readonly Guid FriendlyName = new Guid("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
        public static readonly Guid MediaSource = new Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66");
        public static readonly Guid AdvancedProcessing = new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3");
        public static readonly Guid DefaultStride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public const int FirstVideo = unchecked((int)0xFFFFFFFC);

        // Activadores de las cámaras conectadas; quien llama libera los que no usa.
        static List<IMFActivate> Enumerate()
        {
            var list = new List<IMFActivate>();
            IMFAttributes attrs;
            MFCreateAttributes(out attrs, 1);
            attrs.SetGUID(SourceType, VideoCapture);
            IntPtr array;
            int count;
            MFEnumDeviceSources(attrs, out array, out count);
            Marshal.ReleaseComObject(attrs);
            for (int i = 0; i < count; i++)
            {
                IntPtr p = Marshal.ReadIntPtr(array, i * IntPtr.Size);
                list.Add((IMFActivate)Marshal.GetObjectForIUnknown(p));
                Marshal.Release(p);
            }
            Marshal.FreeCoTaskMem(array);
            return list;
        }

        // Nombres de las cámaras; lista vacía si no hay o si Windows no incluye Media Foundation.
        public static List<string> Names()
        {
            var names = new List<string>();
            bool started = false;
            try
            {
                Mf.Start();
                started = true;
                foreach (var a in Enumerate())
                {
                    try
                    {
                        IntPtr s;
                        int len;
                        a.GetAllocatedString(FriendlyName, out s, out len);
                        names.Add(Marshal.PtrToStringUni(s, len));
                        Marshal.FreeCoTaskMem(s);
                    }
                    catch (COMException) { names.Add("Cámara " + (names.Count + 1)); }
                    Marshal.ReleaseComObject(a);
                }
            }
            catch (COMException) { }
            catch (ArgumentException) { }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            finally { if (started) Mf.MFShutdown(); }
            return names;
        }

        public static IMFActivate Open(int index)
        {
            var all = Enumerate();
            IMFActivate chosen = null;
            for (int i = 0; i < all.Count; i++)
            {
                if (i == Math.Min(Math.Max(index, 0), all.Count - 1)) chosen = all[i];
                else Marshal.ReleaseComObject(all[i]);
            }
            return chosen;
        }

        // Explica en lenguaje claro por qué no se pudo encender la cámara.
        public static string Explain(Exception ex)
        {
            if (ex is DllNotFoundException) return "Esta edición de Windows no incluye los componentes de vídeo (Media Feature Pack).";
            int hr = ex is COMException ? ((COMException)ex).ErrorCode : ex.HResult;
            switch ((uint)hr)
            {
                case 0x80070005:
                    return "Windows no deja usar la cámara.\nActívala en Configuración > Privacidad > Cámara\n(\"Permitir que las aplicaciones de escritorio accedan\").";
                case 0xC00DABE5:
                case 0xC00D3704:
                case 0x80070020:
                case 0x800700AA:
                    return "La cámara está ocupada por otra aplicación.\nCiérrala (Teams, Zoom, Cámara…) y vuelve a intentarlo.";
                case 0xC00DABE4:
                    return "Se desconectó la cámara.";
            }
            return "No se pudo encender la cámara:\n" + ex.Message;
        }
    }

    // Lee fotogramas de la cámara en su propio hilo y los deja listos en BGRA, de arriba abajo.
    class CameraFeed
    {
        readonly int device;
        readonly object gate = new object();
        Thread thread;
        volatile bool stop;
        byte[] work = new byte[0], shared = new byte[0];
        bool fresh;
        int width, height, sharedW, sharedH;
        volatile int frames;

        public Action FrameArrived;
        public Action<string> Failed;

        public CameraFeed(int deviceIndex) { device = deviceIndex; }

        public int Frames { get { return frames; } }

        public void Start()
        {
            thread = new Thread(Run) { IsBackground = true, Name = "Cámara" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        // ReadSample devuelve como mucho tras un fotograma: no hace falta forzar la parada.
        public void Stop()
        {
            stop = true;
            if (thread != null) thread.Join(3000);
        }

        // Intercambia el búfer de quien llama por el último fotograma; false si no hay uno nuevo.
        public bool Take(ref byte[] buffer, out int w, out int h)
        {
            lock (gate)
            {
                w = sharedW;
                h = sharedH;
                if (!fresh) return false;
                var t = buffer;
                buffer = shared;
                shared = t ?? new byte[0];
                fresh = false;
                return true;
            }
        }

        void Run()
        {
            bool started = false;
            IMFActivate activate = null;
            IMFSourceReader reader = null;
            object source = null;
            try
            {
                Mf.Start();
                started = true;
                activate = Cam.Open(device);
                if (activate == null) throw new InvalidOperationException("No se encontró ninguna cámara conectada.");
                activate.ActivateObject(Cam.MediaSource, out source);
                IMFAttributes attrs;
                Cam.MFCreateAttributes(out attrs, 1);
                attrs.SetUINT32(Cam.AdvancedProcessing, 1);
                Cam.MFCreateSourceReaderFromMediaSource(source, attrs, out reader);
                Marshal.ReleaseComObject(attrs);
                ChooseFormat(reader);
                while (!stop)
                {
                    int index, flags;
                    long time;
                    IMFSample sample;
                    reader.ReadSample(Cam.FirstVideo, 0, out index, out flags, out time, out sample);
                    if ((flags & 0x1) != 0) throw new InvalidOperationException("La cámara dejó de responder.");
                    if ((flags & 0x2) != 0) break;
                    if ((flags & 0x20) != 0) ReadSize(reader);
                    if (sample == null) continue;
                    try { Copy(sample); }
                    finally { Marshal.ReleaseComObject(sample); }
                    frames++;
                    var arrived = FrameArrived;
                    if (arrived != null) arrived();
                }
            }
            catch (Exception ex)
            {
                if (!stop && Failed != null) Failed(ex is InvalidOperationException ? ex.Message : Cam.Explain(ex));
            }
            finally
            {
                if (reader != null) Marshal.ReleaseComObject(reader);
                if (activate != null)
                {
                    try { activate.ShutdownObject(); } catch (COMException) { }
                    Marshal.ReleaseComObject(activate);
                }
                if (source != null) Marshal.ReleaseComObject(source);
                if (started) Mf.MFShutdown();
            }
        }

        // Elige el formato nativo más grande hasta 1280×720 y pide RGB32: Windows convierte YUV o MJPEG.
        void ChooseFormat(IMFSourceReader reader)
        {
            IMFMediaType best = null;
            long bestScore = -1, size = 0, rate = 0;
            for (int i = 0; ; i++)
            {
                IMFMediaType t;
                try { reader.GetNativeMediaType(Cam.FirstVideo, i, out t); }
                catch (COMException) { break; }
                long fs, fr;
                try { t.GetUINT64(Mf.FrameSize, out fs); t.GetUINT64(Mf.FrameRate, out fr); }
                catch (COMException) { Marshal.ReleaseComObject(t); continue; }
                long w = fs >> 32, h = fs & 0xFFFFFFFF, num = fr >> 32, den = Math.Max(1, fr & 0xFFFFFFFF);
                double fps = (double)num / den;
                long score = (w <= 1280 && h <= 720 ? 1L << 40 : 0) + (fps >= 24 ? 1L << 39 : 0) + (w <= 1280 ? w * h : 1000000000L / Math.Max(1, w * h)) * 64 + (long)Math.Min(fps, 60);
                if (score > bestScore)
                {
                    if (best != null) Marshal.ReleaseComObject(best);
                    best = t;
                    bestScore = score;
                    size = fs;
                    rate = fr;
                }
                else Marshal.ReleaseComObject(t);
            }
            if (best != null)
            {
                try { reader.SetCurrentMediaType(Cam.FirstVideo, IntPtr.Zero, best); }
                catch (COMException) { }
                Marshal.ReleaseComObject(best);
            }
            IMFMediaType rgb;
            Mf.MFCreateMediaType(out rgb);
            rgb.SetGUID(Mf.MajorType, Mf.Video);
            rgb.SetGUID(Mf.Subtype, Mf.Rgb32);
            try
            {
                if (size != 0) { rgb.SetUINT64(Mf.FrameSize, size); rgb.SetUINT64(Mf.FrameRate, rate); }
                reader.SetCurrentMediaType(Cam.FirstVideo, IntPtr.Zero, rgb);
            }
            catch (COMException)
            {
                // Con medidas exactas a veces no se admite: se deja elegir a Windows.
                Marshal.ReleaseComObject(rgb);
                Mf.MFCreateMediaType(out rgb);
                rgb.SetGUID(Mf.MajorType, Mf.Video);
                rgb.SetGUID(Mf.Subtype, Mf.Rgb32);
                reader.SetCurrentMediaType(Cam.FirstVideo, IntPtr.Zero, rgb);
            }
            Marshal.ReleaseComObject(rgb);
            ReadSize(reader);
        }

        int stride;

        void ReadSize(IMFSourceReader reader)
        {
            IMFMediaType t;
            reader.GetCurrentMediaType(Cam.FirstVideo, out t);
            try
            {
                long fs;
                t.GetUINT64(Mf.FrameSize, out fs);
                width = (int)(fs >> 32);
                height = (int)(fs & 0xFFFFFFFF);
                try { t.GetUINT32(Cam.DefaultStride, out stride); }
                catch (COMException) { stride = width * 4; }
            }
            finally { Marshal.ReleaseComObject(t); }
        }

        void Copy(IMFSample sample)
        {
            if (width <= 0 || height <= 0) return;
            int row = width * 4, length = row * height;
            if (work.Length != length) work = new byte[length];
            IMFMediaBuffer buffer = null;
            try
            {
                sample.GetBufferByIndex(0, out buffer);
                var flat = buffer as IMF2DBuffer;
                if (flat != null)
                {
                    IntPtr scan0;
                    int pitch;
                    flat.Lock2D(out scan0, out pitch);
                    try { for (int y = 0; y < height; y++) Marshal.Copy(scan0 + y * pitch, work, y * row, row); }
                    finally { flat.Unlock2D(); }
                }
                else
                {
                    IntPtr data;
                    int max, cur;
                    buffer.Lock(out data, out max, out cur);
                    try
                    {
                        int pitch = Math.Abs(stride) < row ? row : Math.Abs(stride);
                        if ((long)pitch * height > cur) return;
                        for (int y = 0; y < height; y++)
                        {
                            int src = stride < 0 ? height - 1 - y : y;
                            Marshal.Copy(data + src * pitch, work, y * row, row);
                        }
                    }
                    finally { buffer.Unlock(); }
                }
            }
            finally { if (buffer != null) Marshal.ReleaseComObject(buffer); }
            lock (gate)
            {
                var t = shared;
                shared = work;
                work = t;
                sharedW = width;
                sharedH = height;
                fresh = true;
            }
        }
    }

    // Formas de la ventanita de la cámara.
    enum CamShape { Circle, Rounded, Square }

    class CameraWindow : Window
    {
        internal const double MinSize = 90, MaxSize = 1400;
        readonly CanvasWindow c;
        readonly Grid frame;
        readonly Image image;
        readonly TextBlock status;
        readonly System.Windows.Shapes.Path ring;
        readonly FrameworkElement controls, grip;
        readonly ScaleTransform flip = new ScaleTransform(-1, 1);
        readonly DispatcherTimer topTimer;
        CameraFeed feed;
        WriteableBitmap bitmap;
        byte[] pixels = new byte[0];
        int posted;
        double aspect = 4 / 3.0;
        internal string Problem;

        public CameraWindow(CanvasWindow canvas)
        {
            c = canvas;
            Title = "Cámara de Pizarra";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            };

            image = new Image { Stretch = Stretch.UniformToFill, RenderTransformOrigin = new Point(0.5, 0.5) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            status = new TextBlock { Text = "Encendiendo la cámara…", Foreground = new SolidColorBrush(Ui.Text), FontFamily = Ui.Font, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            frame = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0F, 0x1E)) };
            frame.Children.Add(image);
            frame.Children.Add(status);
            ring = new System.Windows.Shapes.Path { Stroke = Ui.Accent, StrokeThickness = 3, IsHitTestVisible = false, Effect = new DropShadowEffect { Color = Ui.Cyan, BlurRadius = 14, ShadowDepth = 0, Opacity = 0.7 } };

            var bar = Ui.Row();
            bar.Children.Add(SmallButton("", "Cambiar la forma: círculo, rectángulo o cuadrado", delegate { c.SetCameraShape((CamShape)(((int)c.CamShapeKind + 1) % 3)); }));
            bar.Children.Add(SmallButton("", "Espejo", delegate { c.SetCameraMirror(!c.CamMirror); }));
            bar.Children.Add(SmallButton("", "Más opciones: tamaño, posición y cámara", ShowMenu));
            bar.Children.Add(SmallButton("", "Apagar la cámara", delegate { c.ToggleCamera(); }));
            var barCard = new Border { Child = bar, Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x0A, 0x0F, 0x1E)), CornerRadius = new CornerRadius(14), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 0, 0) };
            controls = barCard;

            var gripPath = new System.Windows.Shapes.Path { Data = Geometry.Parse("M16,4 L4,16 M16,9 L9,16 M16,14 L14,16"), Stroke = Brushes.White, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Width = 20, Height = 20 };
            var gripCard = new Border { Child = gripPath, Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x0A, 0x0F, 0x1E)), Cursor = Cursors.SizeNWSE, ToolTip = "Arrastra para cambiar el tamaño (también con la rueda del ratón)", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
            grip = gripCard;

            var root = new Grid { Background = Brushes.Transparent };
            root.Children.Add(frame);
            root.Children.Add(ring);
            root.Children.Add(controls);
            root.Children.Add(grip);
            Content = root;
            controls.Opacity = 0;
            grip.Opacity = 0;
            MouseEnter += delegate { Ui.FadeTo(controls, 1, 150); Ui.FadeTo(grip, 1, 150); };
            MouseLeave += delegate { Ui.FadeTo(controls, 0, 300); Ui.FadeTo(grip, 0, 300); };
            SizeChanged += delegate { Reshape(); };
            HookMove(root);
            HookResize(gripCard);
            MouseWheel += delegate(object s, MouseWheelEventArgs e) { Scale(Math.Pow(1.1, e.Delta / 120.0)); e.Handled = true; };
            MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { ShowMenu(); e.Handled = true; };

            // Otras ventanas "siempre visibles" (la pizarra en pantalla) no deben taparla.
            topTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            topTimer.Tick += delegate { KeepOnTop(); };
            Loaded += delegate { topTimer.Start(); StartFeed(); };
            Closed += delegate { topTimer.Stop(); StopFeed(); };
            ApplySettings();
        }

        static Button SmallButton(string glyph, string tip, Action click)
        {
            var b = Ui.Glyph(glyph, tip, click);
            b.Width = 30;
            b.Height = 30;
            b.FontSize = 13;
            return b;
        }

        internal int FeedFrames { get { return feed != null ? feed.Frames : 0; } }
        internal bool HasPicture { get { return bitmap != null; } }

        void KeepOnTop()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h != IntPtr.Zero && IsVisible) Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0013); // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
        }

        internal void StartFeed()
        {
            StopFeed();
            Problem = null;
            status.Text = "Encendiendo la cámara…";
            status.Visibility = Visibility.Visible;
            var f = new CameraFeed(c.CamDevice);
            f.FrameArrived = delegate
            {
                if (Interlocked.Exchange(ref posted, 1) == 0)
                    Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(Present));
            };
            f.Failed = delegate(string text) { Dispatcher.BeginInvoke(new Action(delegate { ShowProblem(text); })); };
            feed = f;
            f.Start();
        }

        void StopFeed()
        {
            if (feed == null) return;
            var f = feed;
            feed = null;
            f.FrameArrived = null;
            f.Failed = null;
            f.Stop();
        }

        void ShowProblem(string text)
        {
            Problem = text;
            status.Text = text;
            status.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x9B));
            status.Visibility = Visibility.Visible;
            image.Source = null;
            bitmap = null;
            c.Toast(text);
        }

        void Present()
        {
            Interlocked.Exchange(ref posted, 0);
            if (feed == null) return;
            int w, h;
            if (!feed.Take(ref pixels, out w, out h) || w <= 0 || h <= 0 || pixels.Length < w * h * 4) return;
            if (bitmap == null || bitmap.PixelWidth != w || bitmap.PixelHeight != h)
            {
                bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                image.Source = bitmap;
                bool first = aspect <= 0 || Math.Abs(aspect - (double)w / h) > 0.01;
                aspect = (double)w / h;
                if (first) ApplySettings();
            }
            bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
            status.Visibility = Visibility.Collapsed;
        }

        // Proporción de la ventanita: cuadrada para círculo y cuadrado, la de la cámara para el rectángulo.
        double ShapeAspect { get { return c.CamShapeKind == CamShape.Rounded ? aspect : 1; } }

        internal void ApplySettings()
        {
            image.RenderTransform = c.CamMirror ? flip : Transform.Identity;
            double w = Clamp(c.CamWidth);
            Width = w;
            Height = Math.Round(w / ShapeAspect);
            Reshape();
        }

        static double Clamp(double w) { return Math.Max(MinSize, Math.Min(MaxSize, w)); }

        void Reshape()
        {
            double w = ActualWidth > 0 ? ActualWidth : Width, h = ActualHeight > 0 ? ActualHeight : Height;
            if (double.IsNaN(w) || double.IsNaN(h) || w <= 0 || h <= 0) return;
            Geometry clip, edge;
            if (c.CamShapeKind == CamShape.Circle)
            {
                clip = new EllipseGeometry(new Rect(0, 0, w, h));
                edge = new EllipseGeometry(new Rect(1.5, 1.5, w - 3, h - 3));
            }
            else
            {
                double r = Math.Min(w, h) * (c.CamShapeKind == CamShape.Square ? 0.16 : 0.1);
                clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r);
                edge = new RectangleGeometry(new Rect(1.5, 1.5, w - 3, h - 3), r, r);
            }
            frame.Clip = clip;
            ring.Data = edge;
            // En el círculo, las esquinas quedan fuera: se acercan los controles al borde visible.
            grip.Margin = c.CamShapeKind == CamShape.Circle ? new Thickness(0, 0, w * 0.12, h * 0.12) : new Thickness(0, 0, 6, 6);
        }

        // Cambia el tamaño manteniendo el centro.
        internal void Scale(double factor) { Resize(Width * factor); }

        internal void Resize(double width)
        {
            double cx = Left + Width / 2, cy = Top + Height / 2;
            c.CamWidth = Clamp(width);
            ApplySettings();
            Left = cx - Width / 2;
            Top = cy - Height / 2;
            c.SaveCameraSettings();
        }

        // Arrastre manual: DragMove no pinta bien con WS_EX_NOACTIVATE.
        void HookMove(FrameworkElement area)
        {
            Point start = new Point();
            area.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.Handled) return;
                start = e.GetPosition(this);
                area.CaptureMouse();
                e.Handled = true;
            };
            area.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!area.IsMouseCaptured) return;
                var p = e.GetPosition(this);
                Left += p.X - start.X;
                Top += p.Y - start.Y;
            };
            area.MouseLeftButtonUp += delegate
            {
                if (!area.IsMouseCaptured) return;
                area.ReleaseMouseCapture();
                c.SaveCameraSettings();
            };
        }

        // La esquina se arrastra: el tamaño sigue al ratón y la forma mantiene su proporción.
        void HookResize(FrameworkElement handle)
        {
            double offset = 0;
            handle.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                var p = e.GetPosition(this);
                offset = Width - Math.Max(p.X, p.Y * ShapeAspect);
                handle.CaptureMouse();
                e.Handled = true;
            };
            handle.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!handle.IsMouseCaptured) return;
                var p = e.GetPosition(this);
                c.CamWidth = Clamp(Math.Max(p.X, p.Y * ShapeAspect) + offset);
                ApplySettings();
            };
            handle.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                handle.ReleaseMouseCapture();
                c.SaveCameraSettings();
                e.Handled = true;
            };
        }

        void ShowMenu()
        {
            var panel = new StackPanel();
            System.Windows.Controls.Primitives.Popup pop = null;
            c.FillCameraMenu(panel, delegate { pop.IsOpen = false; });
            pop = Ui.Flyout(this, panel, System.Windows.Controls.Primitives.PlacementMode.MousePoint);
            pop.IsOpen = true;
        }

        // Píxeles físicos por punto de WPF.
        internal double Dpi
        {
            get
            {
                var src = PresentationSource.FromVisual(this);
                return src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
            }
        }

        // Rectángulo de la ventanita en píxeles de pantalla, como el área que se graba.
        internal System.Drawing.Rectangle PixelBounds
        {
            get
            {
                double d = Dpi;
                return new System.Drawing.Rectangle((int)Math.Round(Left * d), (int)Math.Round(Top * d), (int)Math.Round(Width * d), (int)Math.Round(Height * d));
            }
        }

        // Coloca la ventanita en una esquina de un área en píxeles de pantalla.
        internal void PlaceInCorner(System.Drawing.Rectangle area, int corner)
        {
            double d = Dpi, margin = 24;
            double maxW = area.Width / d / 2, maxH = area.Height / d / 2;
            if (Width > maxW || Height > maxH)
            {
                c.CamWidth = Clamp(Math.Min(maxW, maxH * ShapeAspect));
                ApplySettings();
            }
            bool right = corner == 0 || corner == 2, bottom = corner == 0 || corner == 1;
            Left = right ? area.Right / d - Width - margin : area.Left / d + margin;
            Top = bottom ? area.Bottom / d - Height - margin : area.Top / d + margin;
        }
    }

    partial class CanvasWindow
    {
        internal const int CamHotkeyId = 0x5A3;
        CameraWindow cam;
        internal CamShape CamShapeKind = CamShape.Circle;
        internal double CamWidth = 240;
        internal bool CamMirror = true;
        internal int CamDevice;
        double camLeft = double.NaN, camTop = double.NaN;

        internal CameraWindow CameraView { get { return cam; } }
        internal bool CameraOn { get { return cam != null; } }

        static string CameraSettingsPath
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pizarra", "camara.txt"); }
        }

        // Botón de cámara y Ctrl+Alt+C: enciende o apaga la ventanita con tu cara.
        internal void ToggleCamera()
        {
            if (cam != null)
            {
                camLeft = cam.Left;
                camTop = cam.Top;
                SaveCameraSettings();
                var w = cam;
                cam = null;
                w.Close();
                Bar.UpdateCam();
                return;
            }
            cam = new CameraWindow(this);
            if (double.IsNaN(camLeft) || double.IsNaN(camTop) || !OnSomeScreen(camLeft, camTop))
            {
                cam.Left = -10000;
                cam.Top = -10000;
                cam.Show();
                cam.PlaceInCorner(MonitorBounds, 0);
            }
            else
            {
                cam.Left = camLeft;
                cam.Top = camTop;
                cam.Show();
            }
            Bar.UpdateCam();
        }

        static bool OnSomeScreen(double left, double top)
        {
            var p = new System.Drawing.Point((int)left + 20, (int)top + 20);
            return System.Windows.Forms.Screen.AllScreens.Any(s => s.Bounds.Contains(p));
        }

        System.Drawing.Rectangle MonitorBounds
        {
            get { return System.Windows.Forms.Screen.AllScreens[Math.Min(MonitorIndex, MonitorCount - 1)].Bounds; }
        }

        internal void SetCameraShape(CamShape shape)
        {
            CamShapeKind = shape;
            if (cam != null) cam.ApplySettings();
            SaveCameraSettings();
        }

        internal void SetCameraMirror(bool mirror)
        {
            CamMirror = mirror;
            if (cam != null) cam.ApplySettings();
            SaveCameraSettings();
        }

        internal void SetCameraWidth(double width)
        {
            CamWidth = width;
            if (cam != null) cam.Resize(width);
            else SaveCameraSettings();
        }

        internal void SetCameraDevice(int index)
        {
            CamDevice = index;
            if (cam != null) cam.StartFeed();
            SaveCameraSettings();
        }

        internal void PlaceCamera(int corner)
        {
            if (cam == null) ToggleCamera();
            cam.PlaceInCorner(RecordArea(), corner);
            SaveCameraSettings();
        }

        // Al grabar una ventana, la cámara se mueve dentro de ella para que salga en el vídeo.
        void KeepCameraInside(System.Drawing.Rectangle area)
        {
            if (cam == null) return;
            if (!area.Contains(cam.PixelBounds)) cam.PlaceInCorner(area, 0);
        }

        // Menú compartido por la flecha de la barra y el botón derecho sobre la cámara.
        internal void FillCameraMenu(StackPanel panel, Action close)
        {
            panel.Children.Add(Ui.MenuItem(CameraOn ? "Apagar la cámara (Ctrl+Alt+C)" : "Encender la cámara (Ctrl+Alt+C)", CameraOn, delegate { close(); ToggleCamera(); }));
            panel.Children.Add(Ui.Caption("Forma"));
            var shapes = Ui.Row();
            foreach (var s in new[] { new { K = CamShape.Circle, T = "Círculo" }, new { K = CamShape.Rounded, T = "Rectángulo" }, new { K = CamShape.Square, T = "Cuadrado" } })
            {
                var kind = s.K;
                var b = Ui.MenuItem(s.T, CamShapeKind == kind, delegate { SetCameraShape(kind); close(); });
                b.HorizontalAlignment = HorizontalAlignment.Left;
                shapes.Children.Add(b);
            }
            panel.Children.Add(shapes);
            panel.Children.Add(Ui.Caption("Tamaño (también arrastrando la esquina o con la rueda)"));
            var sizes = Ui.Row();
            foreach (var s in new[] { new { W = 160.0, T = "S" }, new { W = 240.0, T = "M" }, new { W = 360.0, T = "L" }, new { W = 520.0, T = "XL" } })
            {
                double w = s.W;
                var b = Ui.MenuItem(s.T, Math.Abs(CamWidth - w) < 1, delegate { SetCameraWidth(w); close(); });
                b.HorizontalAlignment = HorizontalAlignment.Left;
                sizes.Children.Add(b);
            }
            var size = new Slider { Width = 150, Minimum = CameraWindow.MinSize, Maximum = 900, Value = CamWidth, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0), ToolTip = "Tamaño de la ventanita" };
            size.ValueChanged += delegate { SetCameraWidth(Math.Round(size.Value)); };
            sizes.Children.Add(size);
            panel.Children.Add(sizes);
            panel.Children.Add(Ui.Caption("Posición"));
            var corners = Ui.Row();
            foreach (var s in new[] { new { C = 3, G = "", T = "Arriba a la izquierda" }, new { C = 2, G = "", T = "Arriba a la derecha" }, new { C = 1, G = "", T = "Abajo a la izquierda" }, new { C = 0, G = "", T = "Abajo a la derecha" } })
            {
                int corner = s.C;
                var b = Ui.MenuItem(s.T, false, delegate { close(); PlaceCamera(corner); });
                b.HorizontalAlignment = HorizontalAlignment.Left;
                b.FontSize = 12;
                corners.Children.Add(b);
            }
            panel.Children.Add(corners);
            panel.Children.Add(Ui.MenuItem("Espejo (como te ves en un espejo)", CamMirror, delegate { close(); SetCameraMirror(!CamMirror); }));
            var names = Cam.Names();
            if (names.Count > 1)
            {
                panel.Children.Add(Ui.Caption("Cámara"));
                for (int i = 0; i < names.Count; i++)
                {
                    int index = i;
                    panel.Children.Add(Ui.MenuItem(names[i], CamDevice == i, delegate { close(); SetCameraDevice(index); }));
                }
            }
            else if (names.Count == 0) panel.Children.Add(Ui.Caption("No se detecta ninguna cámara conectada."));
            var hint = Ui.Caption("La ventanita sale en el vídeo: muévela arrastrando.\nEl micrófono se elige en la flecha junto a REC.");
            panel.Children.Add(hint);
        }

        internal void SaveCameraSettings()
        {
            if (cam != null) { camLeft = cam.Left; camTop = cam.Top; }
            if (!AutosaveEnabled) return;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(CameraSettingsPath));
                File.WriteAllText(CameraSettingsPath, string.Join(";", new[] { ((int)CamShapeKind).ToString(), CamWidth.ToString(CultureInfo.InvariantCulture), CamMirror ? "1" : "0", CamDevice.ToString(), camLeft.ToString(CultureInfo.InvariantCulture), camTop.ToString(CultureInfo.InvariantCulture) }));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void LoadCameraSettings()
        {
            if (!AutosaveEnabled) return;
            try
            {
                if (!File.Exists(CameraSettingsPath)) return;
                var v = File.ReadAllText(CameraSettingsPath).Trim().Split(';');
                if (v.Length < 6) return;
                int shape, device;
                double width, left, top;
                if (int.TryParse(v[0], out shape) && shape >= 0 && shape <= 2) CamShapeKind = (CamShape)shape;
                if (double.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out width)) CamWidth = Math.Max(CameraWindow.MinSize, Math.Min(CameraWindow.MaxSize, width));
                CamMirror = v[2] != "0";
                if (int.TryParse(v[3], out device) && device >= 0) CamDevice = device;
                if (double.TryParse(v[4], NumberStyles.Float, CultureInfo.InvariantCulture, out left)) camLeft = left;
                if (double.TryParse(v[5], NumberStyles.Float, CultureInfo.InvariantCulture, out top)) camTop = top;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void InitCamera()
        {
            LoadCameraSettings();
            LoadRecordRegion();
            Loaded += delegate { ShowRegionFrame(); };
            Closed += delegate
            {
                if (cam != null) { var w = cam; cam = null; w.Close(); }
                if (regionFrame != null) { regionFrame.Close(); regionFrame = null; }
            };
        }

        // ---- Qué se graba: el monitor, una sola ventana o una región ----
        IntPtr recordWindow;
        string recordWindowTitle;
        System.Drawing.Rectangle recordRegion;
        RegionFrame regionFrame;

        internal IntPtr RecordWindow { get { return recordWindow; } }
        internal System.Drawing.Rectangle RecordRegion { get { return recordRegion; } }
        internal bool RegionFrameVisible { get { return regionFrame != null && regionFrame.IsVisible; } }
        internal RegionFrame RegionFrameView { get { return regionFrame; } }

        static string RegionSettingsPath
        {
            get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pizarra", "region.txt"); }
        }

        internal string RecordTargetLabel
        {
            get
            {
                if (recordWindow != IntPtr.Zero) return "Ventana: " + Short(recordWindowTitle, 40);
                if (!recordRegion.IsEmpty) return "Región de " + recordRegion.Width + " × " + recordRegion.Height + " px";
                return "Pantalla completa";
            }
        }

        static string Short(string s, int max) { return s.Length <= max ? s : s.Substring(0, max - 1) + "…"; }

        internal void SetRecordWindow(IntPtr window, string title)
        {
            recordWindow = window;
            recordWindowTitle = title ?? "";
            recordRegion = System.Drawing.Rectangle.Empty;
            SaveRecordRegion();
            ShowRegionFrame();
            Bar.UpdateRec();
            if (window != IntPtr.Zero) Toast("Se grabará solo: " + Short(recordWindowTitle, 50));
        }

        // Zona fija de la pantalla: lo que quede fuera (teleprompter, notas) no sale en el vídeo.
        internal void SetRecordRegion(System.Drawing.Rectangle region)
        {
            recordWindow = IntPtr.Zero;
            region.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen);
            recordRegion = region.Width >= 64 && region.Height >= 64 ? region : System.Drawing.Rectangle.Empty;
            SaveRecordRegion();
            ShowRegionFrame();
            KeepCameraInside(RecordArea());
            Bar.UpdateRec();
            if (!recordRegion.IsEmpty) Toast("Solo se grabará lo que está dentro del marco (" + recordRegion.Width + " × " + recordRegion.Height + " px)");
        }

        // Opción "Una región…": se arrastra el recuadro sobre la pantalla congelada.
        internal void PickRecordRegion()
        {
            if (Recording) { Toast("Para la grabación antes de cambiar la zona."); return; }
            StartRegion(SetRecordRegion);
        }

        internal void ShowRegionFrame()
        {
            if (recordRegion.IsEmpty)
            {
                HideRegionFrame();
                return;
            }
            if (regionFrame == null) regionFrame = new RegionFrame(this);
            regionFrame.Place(recordRegion);
        }

        internal void HideRegionFrame()
        {
            if (regionFrame != null) regionFrame.Hide();
        }

        void SaveRecordRegion()
        {
            if (!AutosaveEnabled) return;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(RegionSettingsPath));
                var r = recordRegion;
                File.WriteAllText(RegionSettingsPath, r.IsEmpty ? "" : r.X + ";" + r.Y + ";" + r.Width + ";" + r.Height);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void LoadRecordRegion()
        {
            if (!AutosaveEnabled) return;
            try
            {
                if (!File.Exists(RegionSettingsPath)) return;
                var v = File.ReadAllText(RegionSettingsPath).Trim().Split(';');
                int x, y, w, h;
                if (v.Length == 4 && int.TryParse(v[0], out x) && int.TryParse(v[1], out y) && int.TryParse(v[2], out w) && int.TryParse(v[3], out h))
                {
                    var r = new System.Drawing.Rectangle(x, y, w, h);
                    r.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen);
                    if (r.Width >= 64 && r.Height >= 64) recordRegion = r;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Área en píxeles de pantalla; si la ventana elegida ya no existe, el monitor actual.
        internal System.Drawing.Rectangle RecordArea()
        {
            if (!recordRegion.IsEmpty) return recordRegion;
            if (recordWindow != IntPtr.Zero)
            {
                System.Drawing.Rectangle r;
                if (WindowList.Bounds(recordWindow, out r))
                {
                    r.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen);
                    if (r.Width >= 64 && r.Height >= 64) return r;
                }
                recordWindow = IntPtr.Zero;
                Toast("La ventana elegida ya no está disponible: se graba la pantalla completa.");
            }
            return MonitorBounds;
        }

        // Antes de la cuenta atrás: la ventana elegida se restaura y pasa al frente.
        void PrepareRecordTarget()
        {
            if (recordWindow == IntPtr.Zero) return;
            if (!WindowList.IsWindow(recordWindow)) return;
            if (WindowList.IsIconic(recordWindow)) WindowList.ShowWindow(recordWindow, 9); // SW_RESTORE
            WindowList.SetForegroundWindow(recordWindow);
        }
    }

    // Marco alrededor de la zona que se graba. Queda justo fuera de ella, no recibe clics
    // y Windows lo excluye de las capturas: nunca sale en el vídeo.
    class RegionFrame : Window
    {
        const int Edge = 4, TagHeight = 24;
        readonly CanvasWindow c;
        readonly Border border;
        readonly TextBlock label;
        readonly Border tag;
        readonly DispatcherTimer timer;
        System.Drawing.Rectangle region;

        public RegionFrame(CanvasWindow canvas)
        {
            c = canvas;
            Title = "Zona de grabación de Pizarra";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, Native.GetWindowLong(h, Native.GWL_EXSTYLE) | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
                Gdi.SetWindowDisplayAffinity(h, 0x11); // WDA_EXCLUDEFROMCAPTURE
            };
            label = new TextBlock { FontFamily = Ui.Font, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            tag = new Border { Child = label, CornerRadius = new CornerRadius(6, 6, 0, 0), Padding = new Thickness(8, 0, 8, 0), Height = TagHeight, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            border = new Border { BorderThickness = new Thickness(Edge), Margin = new Thickness(0, TagHeight, 0, 0) };
            var root = new Grid();
            root.Children.Add(border);
            root.Children.Add(tag);
            Content = root;
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += delegate { Refresh(); };
            IsVisibleChanged += delegate { if (IsVisible) timer.Start(); else timer.Stop(); };
            Closed += delegate { timer.Stop(); };
        }

        internal System.Drawing.Rectangle Region { get { return region; } }
        internal bool ExcludedFromCapture
        {
            get
            {
                int a;
                Gdi.GetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, out a);
                return a == 0x11;
            }
        }

        // Rectángulo de la ventana en píxeles: la zona más el borde y la etiqueta, por fuera.
        internal System.Drawing.Rectangle OuterBounds
        {
            get
            {
                double d = Dpi;
                int e = (int)Math.Ceiling(Edge * d), t = (int)Math.Ceiling(TagHeight * d);
                return new System.Drawing.Rectangle(region.X - e, region.Y - e - t, region.Width + 2 * e, region.Height + 2 * e + t);
            }
        }

        double Dpi
        {
            get
            {
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) return src.CompositionTarget.TransformToDevice.M11;
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96.0;
            }
        }

        internal void Place(System.Drawing.Rectangle area)
        {
            region = area;
            if (!IsVisible)
            {
                Left = -10000;
                Top = -10000;
                Width = 10;
                Height = 10;
                Show();
            }
            var o = OuterBounds;
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), o.X, o.Y, o.Width, o.Height, 0x0010); // SWP_NOACTIVATE
            Refresh();
        }

        void Refresh()
        {
            bool rec = c.Recording;
            label.Text = (rec ? "● GRABANDO   " : "Zona de grabación   ") + region.Width + " × " + region.Height;
            tag.Background = rec ? new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x5C)) : Ui.Accent;
            border.BorderBrush = tag.Background;
            label.Foreground = rec ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x06, 0x12, 0x20));
            var h = new WindowInteropHelper(this).Handle;
            if (h != IntPtr.Zero) Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0013);
        }
    }

    // Ventanas abiertas que se pueden grabar, sin las de Pizarra.
    static class WindowList
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        public static List<KeyValuePair<IntPtr, string>> Open()
        {
            var list = new List<KeyValuePair<IntPtr, string>>();
            int own = System.Diagnostics.Process.GetCurrentProcess().Id;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true; // GW_OWNER: solo ventanas principales
                int pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == own) return true;
                int len = GetWindowTextLength(h);
                if (len == 0) return true;
                int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true; // DWMWA_CLOAKED
                var sb = new StringBuilder(len + 1);
                GetWindowText(h, sb, sb.Capacity);
                string title = sb.ToString();
                if (title == "Program Manager") return true;
                list.Add(new KeyValuePair<IntPtr, string>(h, title));
                return true;
            }, IntPtr.Zero);
            return list;
        }

        // Borde visible de la ventana, sin la sombra invisible de Windows 10 y 11.
        public static bool Bounds(IntPtr h, out System.Drawing.Rectangle bounds)
        {
            bounds = System.Drawing.Rectangle.Empty;
            if (!IsWindow(h) || IsIconic(h)) return false;
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0 && !GetWindowRect(h, out r)) return false; // DWMWA_EXTENDED_FRAME_BOUNDS
            bounds = System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return bounds.Width > 0 && bounds.Height > 0;
        }
    }
}
