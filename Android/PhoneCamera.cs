using System.Runtime.InteropServices;
using Android;
using Android.App;
using Android.Content.PM;
using Android.Graphics;
using Android.Hardware.Camera2;
using Android.Hardware.Camera2.Params;
using Android.Media;
using Android.OS;
using Android.Views;
using KillerPDF.Screens;
using Picture = KillerPDF.Screens.Picture;

namespace KillerPDF.Phone
{
    /// <summary>The back camera through Android's Camera2, with no package beyond Android itself. Two
    /// pictures come from it at once: small ones, about thirty a second, that show what it sees, and on
    /// request one as large as it takes them, as a JPEG. Both are turned upright here, so the screens get
    /// pages the right way up however the phone is held to the sensor.</summary>
    internal sealed class PhoneCamera(MainActivity activity) : ICamera
    {
        private const int RequestCode = 4171;

        private HandlerThread? _thread;
        private Handler? _handler;
        private CameraDevice? _device;
        private CameraCaptureSession? _session;
        private ImageReader? _small, _large;
        private int _turn;
        private TaskCompletionSource<Picture>? _taking;

        public async Task<bool> Allowed()
        {
            if (activity.CheckSelfPermission(Manifest.Permission.Camera) == Permission.Granted) return true;
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            activity.Answered = (code, granted) => { if (code == RequestCode) answer.TrySetResult(granted); };
            activity.RequestPermissions([Manifest.Permission.Camera], RequestCode);
            return await answer.Task;
        }

        public async Task Start(Action<Picture> seen)
        {
            var manager = (CameraManager)activity.GetSystemService(Android.Content.Context.CameraService)!;
            string id = Back(manager) ?? throw new InvalidOperationException("This phone has no back camera.");
            var traits = manager.GetCameraCharacteristics(id);
            var sizes = (StreamConfigurationMap)traits.Get(CameraCharacteristics.ScalerStreamConfigurationMap!)!;
            _turn = ((Java.Lang.Integer)traits.Get(CameraCharacteristics.SensorOrientation!)!).IntValue();
            var small = Nearest(sizes.GetOutputSizes((int)ImageFormatType.Yuv420888)!, 960);
            var large = Nearest(sizes.GetOutputSizes((int)ImageFormatType.Jpeg)!, 4096);

            _thread = new HandlerThread("KillerPDF camera");
            _thread.Start();
            _handler = new Handler(_thread.Looper!);
            _small = ImageReader.NewInstance(small.Width, small.Height, ImageFormatType.Yuv420888, 2);
            _small.SetOnImageAvailableListener(new Arrived(reader =>
            {
                using var image = reader.AcquireLatestImage();
                if (image != null) seen(Upright(Yuv(image), _turn));
            }), _handler);
            _large = ImageReader.NewInstance(large.Width, large.Height, ImageFormatType.Jpeg, 2);
            _large.SetOnImageAvailableListener(new Arrived(reader =>
            {
                using var image = reader.AcquireNextImage();
                if (image == null || _taking is not { } taking) return;
                _taking = null;
                try { taking.TrySetResult(Jpeg(image, _turn)); }
                catch (Exception ex) { taking.TrySetException(ex); }
            }), _handler);

            var opened = new TaskCompletionSource<CameraDevice>(TaskCreationOptions.RunContinuationsAsynchronously);
            manager.OpenCamera(id, new DeviceState(opened), _handler);
            _device = await opened.Task;

            var configured = new TaskCompletionSource<CameraCaptureSession>(TaskCreationOptions.RunContinuationsAsynchronously);
            _device.CreateCaptureSession(new SessionConfiguration((int)SessionType.Regular,
                [new OutputConfiguration(_small.Surface!), new OutputConfiguration(_large.Surface!)],
                new OnHandler(_handler), new SessionState(configured)));
            _session = await configured.Task;
            var request = _device.CreateCaptureRequest(CameraTemplate.Preview);
            request.AddTarget(_small.Surface!);
            request.Set(CaptureRequest.ControlAfMode!, Java.Lang.Integer.ValueOf((int)ControlAFMode.ContinuousPicture));
            _session.SetRepeatingRequest(request.Build(), null, _handler);
        }

        public Task<Picture> Take()
        {
            if (_device == null || _session == null || _large == null) throw new InvalidOperationException("The camera is not on.");
            var taking = new TaskCompletionSource<Picture>(TaskCreationOptions.RunContinuationsAsynchronously);
            _taking = taking;
            var request = _device.CreateCaptureRequest(CameraTemplate.StillCapture);
            request.AddTarget(_large.Surface!);
            request.Set(CaptureRequest.ControlAfMode!, Java.Lang.Integer.ValueOf((int)ControlAFMode.ContinuousPicture));
            request.Set(CaptureRequest.JpegQuality!, Java.Lang.Byte.ValueOf((sbyte)92));
            _session.Capture(request.Build(), null, _handler);
            return taking.Task;
        }

        public void Stop()
        {
            _taking?.TrySetCanceled();
            _taking = null;
            try { _session?.Close(); } catch (Java.Lang.Exception) { }
            try { _device?.Close(); } catch (Java.Lang.Exception) { }
            _small?.Close();
            _large?.Close();
            _thread?.QuitSafely();
            (_session, _device, _small, _large, _thread, _handler) = (null, null, null, null, null, null);
        }

        private static string? Back(CameraManager manager)
        {
            foreach (string id in manager.GetCameraIdList())
                if (manager.GetCameraCharacteristics(id).Get(CameraCharacteristics.LensFacing!) is Java.Lang.Integer facing
                    && facing.IntValue() == (int)LensFacing.Back) return id;
            return null;
        }

        // The largest four by three size whose long side is at most this, or else the nearest to it.
        private static Android.Util.Size Nearest(Android.Util.Size[] sizes, int longest)
        {
            static bool FourByThree(Android.Util.Size s) => Math.Abs(s.Width * 3 - s.Height * 4) <= s.Height / 20;
            var fitting = sizes.Where(s => Math.Max(s.Width, s.Height) <= longest).ToList();
            var pick = fitting.Where(FourByThree).OrderByDescending(s => s.Width * s.Height).FirstOrDefault()
                ?? fitting.OrderByDescending(s => s.Width * s.Height).FirstOrDefault()
                ?? sizes.OrderBy(s => s.Width * s.Height).First();
            return pick;
        }

        // The small picture's three planes, light and two colors, as blue, green, red and alpha.
        private static Picture Yuv(Image image)
        {
            int w = image.Width, h = image.Height;
            var planes = image.GetPlanes()!;
            byte[] y = Bytes(planes[0], out int yRow, out _), u = Bytes(planes[1], out int uvRow, out int uvStep), v = Bytes(planes[2], out _, out _);
            var bgra = new byte[w * h * 4];
            for (int row = 0; row < h; row++)
            {
                int yAt = row * yRow, uvAt = (row >> 1) * uvRow;
                for (int col = 0; col < w; col++)
                {
                    int l = y[yAt + col] - 16, cb = u[uvAt + (col >> 1) * uvStep] - 128, cr = v[uvAt + (col >> 1) * uvStep] - 128;
                    int c = 298 * Math.Max(0, l), at = (row * w + col) * 4;
                    bgra[at] = Clamp((c + 516 * cb + 128) >> 8);
                    bgra[at + 1] = Clamp((c - 100 * cb - 208 * cr + 128) >> 8);
                    bgra[at + 2] = Clamp((c + 409 * cr + 128) >> 8);
                    bgra[at + 3] = 255;
                }
            }
            return new(bgra, w, h);
        }

        private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

        private static byte[] Bytes(Image.Plane plane, out int row, out int step)
        {
            (row, step) = (plane.RowStride, plane.PixelStride);
            var buffer = plane.Buffer!;
            var bytes = new byte[buffer.Remaining()];
            Marshal.Copy(buffer.GetDirectBufferAddress() + buffer.Position(), bytes, 0, bytes.Length);
            return bytes;
        }

        // The large picture, decoded by Android, turned upright.
        private static Picture Jpeg(Image image, int turn)
        {
            var bytes = Bytes(image.GetPlanes()![0], out _, out _);
            using var decoded = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length) ?? throw new IOException("The camera's picture could not be read.");
            using var upright = turn == 0 ? decoded : Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, Turned(turn), true)!;
            return Pixels(upright);
        }

        private static Matrix Turned(int degrees)
        {
            var matrix = new Matrix();
            matrix.PostRotate(degrees);
            return matrix;
        }

        /// <summary>A bitmap's pixels as blue, green, red and alpha. Android keeps them red first.</summary>
        internal static Picture Pixels(Bitmap bitmap)
        {
            using var argb = bitmap.GetConfig() == Bitmap.Config.Argb8888 ? null : bitmap.Copy(Bitmap.Config.Argb8888!, false);
            var source = argb ?? bitmap;
            int w = source.Width, h = source.Height;
            var pixels = new byte[w * h * 4];
            using (var buffer = Java.Nio.ByteBuffer.AllocateDirect(pixels.Length))
            {
                source.CopyPixelsToBuffer(buffer);
                Marshal.Copy(buffer.GetDirectBufferAddress(), pixels, 0, pixels.Length);
            }
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            return new(pixels, w, h);
        }

        /// <summary>Blue, green, red and alpha bytes as a JPEG, through Android's own encoder.</summary>
        internal static byte[] Encode(byte[] bgra, int width, int height)
        {
            var rgba = new byte[bgra.Length];
            for (int i = 0; i < rgba.Length; i += 4) (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (bgra[i + 2], bgra[i + 1], bgra[i], 255);
            using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
            using (var buffer = Java.Nio.ByteBuffer.Wrap(rgba)) bitmap.CopyPixelsFromBuffer(buffer);
            using var output = new MemoryStream();
            bitmap.Compress(Bitmap.CompressFormat.Jpeg!, 85, output);
            return output.ToArray();
        }

        // The small picture, turned by the sensor's quarter turns.
        private static Picture Upright(Picture picture, int degrees)
        {
            for (int turned = 0; turned < ((degrees % 360) + 360) % 360; turned += 90) picture = ScanPictures.Turn(picture);
            return picture;
        }

        private sealed class Arrived(Action<ImageReader> arrived) : Java.Lang.Object, ImageReader.IOnImageAvailableListener
        {
            public void OnImageAvailable(ImageReader? reader)
            {
                if (reader == null) return;
                try { arrived(reader); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("KillerPDF", ex.ToString()); }
            }
        }

        private sealed class DeviceState(TaskCompletionSource<CameraDevice> opened) : CameraDevice.StateCallback
        {
            public override void OnOpened(CameraDevice camera) => opened.TrySetResult(camera);

            public override void OnDisconnected(CameraDevice camera)
            {
                camera.Close();
                opened.TrySetException(new IOException("The camera went away."));
            }

            public override void OnError(CameraDevice camera, CameraError error)
            {
                camera.Close();
                opened.TrySetException(new IOException($"The camera reported an error ({error})."));
            }
        }

        // Runs what the camera reports on the camera's own thread. A handler whose thread has ended takes nothing more.
        private sealed class OnHandler(Handler handler) : Java.Lang.Object, Java.Util.Concurrent.IExecutor
        {
            public void Execute(Java.Lang.IRunnable? command)
            {
                if (command != null && !handler.Post(command)) throw new Java.Util.Concurrent.RejectedExecutionException();
            }
        }

        private sealed class SessionState(TaskCompletionSource<CameraCaptureSession> configured) : CameraCaptureSession.StateCallback
        {
            public override void OnConfigured(CameraCaptureSession session) => configured.TrySetResult(session);

            public override void OnConfigureFailed(CameraCaptureSession session) =>
                configured.TrySetException(new IOException("The camera could not be set up."));
        }
    }
}
