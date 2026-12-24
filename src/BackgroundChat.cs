using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;

namespace WSHelper
{
    // Windows Graphics Capture is scoped to the chosen HWND. Read only the
    // requested client area, without capturing WSHelper's own overlay.
    internal sealed class BackgroundChat : IDisposable
    {
        [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMemoryBufferByteAccess
        {
            void GetBuffer(out IntPtr pixels, out uint capacity);
        }
        [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICaptureInterop
        {
            IntPtr CreateForWindow(IntPtr handle,ref Guid iid);
        }
        [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(IntPtr adapter,int driver,IntPtr software,
            uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,out int level,out IntPtr context);
        [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr result);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out Native.Rect rect,int size);

        private IDirect3DDevice device;
        private Direct3D11CaptureFramePool pool;
        private GraphicsCaptureSession session;
        private GraphicsCaptureItem item;
        private int width, height;

        private static IDirect3DDevice Device()
        {
            IntPtr d=IntPtr.Zero,context=IntPtr.Zero,dxgi=IntPtr.Zero,obj=IntPtr.Zero;
            try
            {
                int level;
                Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out d,out level,out context));
                var id=new Guid("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d,ref id,out dxgi));
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out obj));
                return (IDirect3DDevice)Marshal.GetObjectForIUnknown(obj);
            }
            finally
            {
                foreach(var p in new[]{obj,dxgi,context,d}) if (p!=IntPtr.Zero) Marshal.Release(p);
            }
        }

        public void Start(IntPtr hwnd)
        {
            if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException();
            var factory=(ICaptureInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            Guid iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
            IntPtr ptr=factory.CreateForWindow(hwnd,ref iid);
            try { item=(GraphicsCaptureItem)Marshal.GetObjectForIUnknown(ptr); }
            finally { if (ptr!=IntPtr.Zero) Marshal.Release(ptr); }
            device=Device();
            width=item.Size.Width; height=item.Size.Height;
            pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,item.Size);
            session=pool.CreateCaptureSession(item);
            session.StartCapture();
        }

        public ChatFrame Read(Game game)
        {
            var area=new Rectangle(3,game.Bounds.Height-ChatFrame.BottomOffset,ChatFrame.Columns,ChatFrame.Height);
            return ReadArea<ChatFrame>(game,area,ChatFrame.Filter);
        }

        private Direct3D11CaptureFrame NextFrame(bool latest)
        {
            var frame=pool.TryGetNextFrame();
            if(frame==null || !latest) return frame;
            try
            {
                // The pool has only two buffers. Prefer the most recent frame
                // after an expensive search, without starving a busy window.
                var next=pool.TryGetNextFrame();
                if(next==null) return frame;
                frame.Dispose();
                return next;
            }
            catch {frame.Dispose();throw;}
        }

        internal long FrameMilliseconds {get;private set;}
        public T ReadArea<T>(Game game,Rectangle area,Func<Bitmap,T> filter,bool latest=false) where T:class
        {
            if (game.Minimized) return null;
            using(var frame=NextFrame(latest))
            {
                if (frame==null) return null;
                FrameMilliseconds=frame.SystemRelativeTime.Ticks/TimeSpan.TicksPerMillisecond;
                if (width!=frame.ContentSize.Width || height!=frame.ContentSize.Height)
                    throw new InvalidOperationException("Window size changed");
                Native.Rect bounds;
                if (DwmGetWindowAttribute(game.Handle,9,out bounds,16)!=0) return null;
                int x=game.Bounds.Left-bounds.Left+area.X,y=game.Bounds.Top-bounds.Top+area.Y;
                int w=area.Width,h=area.Height;
                if(x<0 || y<0 || x+w>width || y+h>height) return null;
                var op=SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
                try
                {
                    using (var done=new ManualResetEventSlim(false))
                    {
                        op.Completed=delegate {done.Set();};
                        done.Wait();
                    }
                    using (var image=op.GetResults())
                    using (var buffer=image.LockBuffer(BitmapBufferAccessMode.Read))
                    using (var reference=buffer.CreateReference())
                    {
                        var plane=buffer.GetPlaneDescription(0);
                        IntPtr pixels;
                        uint capacity;
                        ((IMemoryBufferByteAccess)reference).GetBuffer(out pixels,out capacity);
                        int start=plane.StartIndex+y*plane.Stride+x*4;
                        if (start<0 || plane.Stride<width*4 || (long)start+(h-1)*plane.Stride+w*4>capacity) return null;
                        using (var cropped=new Bitmap(w,h,plane.Stride,PixelFormat.Format32bppRgb,pixels+start))
                            return filter(cropped);
                    }
                }
                finally { op.Close(); }
            }
        }

        public void Dispose()
        {
            if (session!=null) session.Dispose();
            if (pool!=null) pool.Dispose();
            if (device!=null) device.Dispose();
            session=null;pool=null;device=null;item=null;
        }
    }
}
