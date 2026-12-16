using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Win32.SyncCenter
{
    internal static class MessagePump
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG lpMsg);

        public static bool Wait(WaitHandle handle, int timeoutMs)
        {
            int start = Environment.TickCount;
            while (true)
            {
                if (handle.WaitOne(10)) return true;
                Pump();
                if (timeoutMs >= 0 && unchecked(Environment.TickCount - start) >= timeoutMs)
                {
                    return handle.WaitOne(0);
                }
            }
        }

        public static void Pump()
        {
            MSG msg;
            while (PeekMessage(out msg, IntPtr.Zero, 0, 0, 1))
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
    }
}
