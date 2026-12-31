// Silencio del micrófono en Windows (Core Audio).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DualSenseApp
{
    /// <summary>
    /// Actúa sobre todos los micrófonos activos: Discord puede usar uno que no sea el predeterminado,
    /// y la luz del mando no debe decir «silenciado» si alguno sigue abierto.
    /// </summary>
    public class Micro
    {
        readonly HashSet<string> silenciadosAqui = new HashSet<string>();

        /// <summary>null si no hay ningún micrófono; true si todos están silenciados.</summary>
        public static bool? Silenciado()
        {
            bool? r = null;
            Recorrer(delegate(string id, IAudioEndpointVolume v)
            {
                bool m;
                Marshal.ThrowExceptionForHR(v.GetMute(out m));
                r = (r ?? true) && m;
            });
            return r;
        }

        public void Silenciar()
        {
            Recorrer(delegate(string id, IAudioEndpointVolume v)
            {
                bool m;
                Marshal.ThrowExceptionForHR(v.GetMute(out m));
                if (m) return;
                Poner(v, true);
                silenciadosAqui.Add(id);
            });
        }

        /// <summary>Abre los que se silenciaron aquí. Si no consta ninguno (p. ej. la app se reinició), abre todos.</summary>
        public void Abrir()
        {
            bool todos = silenciadosAqui.Count == 0;
            Recorrer(delegate(string id, IAudioEndpointVolume v) { if (todos || silenciadosAqui.Contains(id)) Poner(v, false); });
            silenciadosAqui.Clear();
        }

        public bool HaySilenciadosAqui { get { return silenciadosAqui.Count > 0; } }

        static void Poner(IAudioEndpointVolume v, bool m)
        {
            Guid g = Guid.Empty;
            Marshal.ThrowExceptionForHR(v.SetMute(m, ref g));
        }

        static void Recorrer(Action<string, IAudioEndpointVolume> hacer)
        {
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDeviceCollection col = null;
            try
            {
                Marshal.ThrowExceptionForHR(en.EnumAudioEndpoints(1, 1, out col)); // captura, activos
                int n;
                Marshal.ThrowExceptionForHR(col.GetCount(out n));
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d = null;
                    object o = null;
                    try
                    {
                        Marshal.ThrowExceptionForHR(col.Item(i, out d));
                        string id;
                        Marshal.ThrowExceptionForHR(d.GetId(out id));
                        Guid g = typeof(IAudioEndpointVolume).GUID;
                        Marshal.ThrowExceptionForHR(d.Activate(ref g, 23, IntPtr.Zero, out o));
                        hacer(id, (IAudioEndpointVolume)o);
                    }
                    finally
                    {
                        if (o != null) Marshal.ReleaseComObject(o);
                        if (d != null) Marshal.ReleaseComObject(d);
                    }
                }
            }
            finally
            {
                if (col != null) Marshal.ReleaseComObject(col);
                Marshal.ReleaseComObject(en);
            }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flujo, int estado, out IMMDeviceCollection c);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int Item(int i, out IMMDevice d);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int acceso, out IntPtr p);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            void NoUsado1(); void NoUsado2(); void NoUsado3(); void NoUsado4(); void NoUsado5(); void NoUsado6();
            void NoUsado7(); void NoUsado8(); void NoUsado9(); void NoUsado10(); void NoUsado11();
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid contexto);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
    }
}
