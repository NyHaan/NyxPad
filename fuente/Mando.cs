// Comunicación directa con el DualSense por HID (USB y Bluetooth), sin drivers añadidos.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace DualSenseApp
{
    public class Luces
    {
        public byte R, G, B;
        public int Jugador;       // 0 = apagado, 1..5
        public int BrilloJugador; // 0 alto, 1 medio, 2 bajo
        public int Micro;         // 0 apagado, 1 fijo, 2 parpadeo
        public Luces Copia() { return (Luces)MemberwiseClone(); }
    }

    public class Entrada
    {
        public byte LX = 128, LY = 128, RX = 128, RY = 128, L2, R2, B0 = 8, B1, B2;
        public int Bateria = -1;  // porcentaje aproximado
        public int AX, AY, AZ;    // acelerómetro, 8192 = 1 g
        public int GX, GY, GZ;    // giroscopio, 16,4 = 1 grado por segundo
        public uint Reloj;        // reloj del sensor, en tercios de microsegundo
        public int T1X = -1, T1Y, T2X = -1, T2Y; // dedos en el panel (1920x1080); -1 = no toca
        public int Carga;         // 0 gastando, 1 cargando, 2 completa
    }

    public class Medida
    {
        public int Muestras;
        public double MediaMs, P99Ms, MaxMs;
        public double Hz { get { return MediaMs > 0 ? 1000.0 / MediaMs : 0; } }
    }

    /// <summary>Montaje e interpretación de paquetes. Sin hardware, para poder probarlo aparte.</summary>
    public static class Protocolo
    {
        static readonly byte[] Jugadores = { 0x00, 0x04, 0x0A, 0x15, 0x1B, 0x1F };
        static readonly uint[] Tabla = CrearTabla();

        static uint[] CrearTabla()
        {
            uint[] t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[i] = c;
            }
            return t;
        }

        public static uint Crc(byte semilla, byte[] d, int n)
        {
            uint c = 0xFFFFFFFFu;
            c = Tabla[(c ^ semilla) & 0xFF] ^ (c >> 8);
            for (int i = 0; i < n; i++) c = Tabla[(c ^ d[i]) & 0xFF] ^ (c >> 8);
            return ~c;
        }

        /// <summary>Envuelve los 47 bytes comunes en un paquete USB (0x02) o Bluetooth (0x31 con CRC).</summary>
        public static byte[] Envolver(byte[] comun, bool bt, int secuencia, int largoUsb)
        {
            if (!bt)
            {
                byte[] u = new byte[Math.Max(48, largoUsb)];
                u[0] = 0x02;
                Array.Copy(comun, 0, u, 1, 47);
                return u;
            }
            byte[] b = new byte[78];
            b[0] = 0x31;
            b[1] = (byte)((secuencia & 0x0F) << 4);
            b[2] = 0x10;
            Array.Copy(comun, 0, b, 3, 47);
            uint crc = Crc(0xA2, b, 74);
            for (int i = 0; i < 4; i++) b[74 + i] = (byte)(crc >> (8 * i));
            return b;
        }

        public static byte[] ComunLuces(Luces l)
        {
            byte[] c = new byte[47];
            c[1] = 0x01 | 0x04 | 0x10;  // LED del micro, barra de luz y LED de jugador
            c[8] = (byte)l.Micro;
            c[38] = 0x01;               // brillo de los LED de jugador
            c[42] = (byte)l.BrilloJugador;
            c[43] = (byte)(Jugadores[Math.Max(0, Math.Min(5, l.Jugador))] | 0x20);
            c[44] = l.R; c[45] = l.G; c[46] = l.B;
            return c;
        }

        /// <summary>Quita la animación azul de arranque; sin esto el mando ignora el color por Bluetooth.</summary>
        public static byte[] ComunIniciarLuces()
        {
            byte[] c = new byte[47];
            c[38] = 0x02;
            c[41] = 0x02;
            return c;
        }

        public static byte[] ComunVibrar(byte fuerte, byte suave, bool firmwareNuevo)
        {
            byte[] c = new byte[47];
            c[0] = (byte)(firmwareNuevo ? 0x02 : 0x03);
            c[2] = suave;
            c[3] = fuerte;
            if (firmwareNuevo) c[38] = 0x04;
            return c;
        }

        public static Entrada Leer(byte[] d, int n)
        {
            int o;
            if (d[0] == 0x01 && n >= 64 && n < 78) o = 1;   // USB
            else if (d[0] == 0x31 && n >= 78) o = 2;        // Bluetooth completo
            else return null;
            Entrada e = new Entrada();
            e.LX = d[o]; e.LY = d[o + 1]; e.RX = d[o + 2]; e.RY = d[o + 3];
            e.L2 = d[o + 4]; e.R2 = d[o + 5];
            e.B0 = d[o + 7]; e.B1 = d[o + 8]; e.B2 = d[o + 9];
            e.AX = BitConverter.ToInt16(d, o + 21); e.AY = BitConverter.ToInt16(d, o + 23); e.AZ = BitConverter.ToInt16(d, o + 25);
            e.GX = BitConverter.ToInt16(d, o + 15); e.GY = BitConverter.ToInt16(d, o + 17); e.GZ = BitConverter.ToInt16(d, o + 19);
            e.Reloj = BitConverter.ToUInt32(d, o + 27);
            if ((d[o + 32] & 0x80) == 0) { e.T1X = d[o + 33] | (d[o + 34] & 0x0F) << 8; e.T1Y = d[o + 34] >> 4 | d[o + 35] << 4; }
            if ((d[o + 36] & 0x80) == 0) { e.T2X = d[o + 37] | (d[o + 38] & 0x0F) << 8; e.T2Y = d[o + 38] >> 4 | d[o + 39] << 4; }
            byte s = d[o + 52];
            int estado = s >> 4;
            if (estado <= 2)
            {
                e.Carga = estado;
                e.Bateria = estado == 2 ? 100 : Math.Min(100, (s & 0x0F) * 10 + 5);
            }
            return e;
        }
    }

    public class Mando : IDisposable
    {
        public string Ruta { get; private set; }
        public bool Bluetooth { get; private set; }
        public bool Edge { get; private set; }
        public int VersionFirmware { get; private set; }
        public string FechaFirmware { get; private set; }
        public volatile Entrada Ultima = new Entrada();
        public readonly Postura Postura = new Postura();
        public event Action Desconectado, BotonMicro;

        SafeFileHandle h;
        int largoEntrada, largoSalida, secuencia;
        volatile bool cerrado, leyendo;
        Thread lector, escritor, vigilante;
        volatile int turnoVigilante;
        bool vigilando;
        readonly AutoResetEvent hayDatos = new AutoResetEvent(false);
        readonly object cerrojo = new object(), lecturaSuelta = new object();
        ulong direccion; // Bluetooth, para poder apagarlo
        readonly Queue<byte[]> cola = new Queue<byte[]>();
        Luces pendiente;
        const int MaxMuestras = 1000;
        readonly double[] intervalos = new double[MaxMuestras];
        int nInt, posInt;

        class Info { public string Ruta; public bool Bt, Edge; public int Ent, Sal; }

        public static string RutaPreferida()
        {
            List<Info> l = Enumerar();
            return l.Count == 0 ? null : l[0].Ruta;
        }

        public static Mando Abrir()
        {
            foreach (Info i in Enumerar())
            {
                SafeFileHandle s = N.CreateFile(i.Ruta, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                if (s.IsInvalid) { s.Dispose(); continue; }
                Mando m = new Mando();
                m.h = s; m.Ruta = i.Ruta; m.Bluetooth = i.Bt; m.Edge = i.Edge;
                m.largoEntrada = i.Ent; m.largoSalida = i.Sal;
                m.Iniciar();
                return m;
            }
            return null;
        }

        static List<Info> Enumerar()
        {
            List<Info> res = new List<Info>();
            Guid g;
            N.HidD_GetHidGuid(out g);
            IntPtr set = N.SetupDiGetClassDevs(ref g, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) return res;
            try
            {
                N.SP_INTERFACE d = new N.SP_INTERFACE();
                d.cbSize = Marshal.SizeOf(typeof(N.SP_INTERFACE));
                for (int i = 0; N.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    int tam;
                    N.SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out tam, IntPtr.Zero);
                    if (tam <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(tam);
                    string ruta = null;
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (N.SetupDiGetDeviceInterfaceDetail(set, ref d, buf, tam, out tam, IntPtr.Zero))
                            ruta = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (ruta == null || ruta.ToLowerInvariant().IndexOf("054c") < 0) continue;
                    Info inf = Consultar(ruta);
                    if (inf != null) res.Add(inf);
                }
            }
            finally { N.SetupDiDestroyDeviceInfoList(set); }
            res.Sort(delegate(Info a, Info b) { return a.Bt.CompareTo(b.Bt); }); // el cable tiene preferencia
            return res;
        }

        static Info Consultar(string ruta)
        {
            using (SafeFileHandle s = N.CreateFile(ruta, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (s.IsInvalid) return null;
                N.HIDD_ATTRIBUTES a = new N.HIDD_ATTRIBUTES();
                a.Size = Marshal.SizeOf(typeof(N.HIDD_ATTRIBUTES));
                if (!N.HidD_GetAttributes(s, ref a) || a.VendorID != 0x054C) return null;
                if (a.ProductID != 0x0CE6 && a.ProductID != 0x0DF2) return null;
                IntPtr pp;
                if (!N.HidD_GetPreparsedData(s, out pp)) return null;
                N.HIDP_CAPS c;
                int r = N.HidP_GetCaps(pp, out c);
                N.HidD_FreePreparsedData(pp);
                if (r != 0x00110000 || c.UsagePage != 1 || c.Usage != 5) return null;
                Info i = new Info();
                i.Ruta = ruta; i.Edge = a.ProductID == 0x0DF2;
                i.Ent = c.InputReportByteLength; i.Sal = c.OutputReportByteLength;
                i.Bt = c.InputReportByteLength >= 78;
                return i;
            }
        }

        void Iniciar()
        {
            byte[] f = new byte[64];
            f[0] = 0x20;
            if (N.HidD_GetFeature(h, f, f.Length))
            {
                VersionFirmware = f[44] | (f[45] << 8);
                FechaFirmware = System.Text.Encoding.ASCII.GetString(f, 1, 11).Trim('\0', ' ');
            }
            if (Bluetooth)
            {
                byte[] cal = new byte[41];  // leerlo activa el modo completo por Bluetooth
                cal[0] = 0x05;
                N.HidD_GetFeature(h, cal, cal.Length);
                byte[] par = new byte[20];
                par[0] = 0x09;
                if (N.HidD_GetFeature(h, par, par.Length))
                    for (int i = 6; i >= 1; i--) direccion = (direccion << 8) | par[i];
            }
            cola.Enqueue(Protocolo.ComunIniciarLuces());
            escritor = new Thread(Escribir);
            escritor.IsBackground = true;
            escritor.Start();
            hayDatos.Set();
        }

        public void Poner(Luces l)
        {
            lock (cerrojo) pendiente = l.Copia();
            hayDatos.Set();
        }

        public void Vibrar(byte fuerte, byte suave)
        {
            // El modo de vibración moderno existe desde la versión de firmware 2.21 (0x0215); el Edge lo trae siempre.
            bool nuevo = Edge || VersionFirmware >= 0x0215;
            lock (cerrojo) cola.Enqueue(Protocolo.ComunVibrar(fuerte, suave, nuevo));
            hayDatos.Set();
        }

        void Escribir()
        {
            while (true)
            {
                hayDatos.WaitOne();
                while (!cerrado)
                {
                    byte[] comun = null;
                    bool esInicio = false;
                    lock (cerrojo)
                    {
                        if (cola.Count > 0) { comun = cola.Dequeue(); esInicio = comun[41] != 0; }
                        else if (pendiente != null) { comun = Protocolo.ComunLuces(pendiente); pendiente = null; }
                    }
                    if (comun == null) break;
                    byte[] p = Protocolo.Envolver(comun, Bluetooth, secuencia++, largoSalida);
                    if (!Transferir(true, p, 1000)) { Perdido(); return; }
                    Thread.Sleep(esInicio ? 60 : 12); // no saturar el enlace al arrastrar el selector
                }
                if (cerrado) return;
            }
        }

        public void LeerEntrada(bool activo)
        {
            if (activo == leyendo || cerrado) return;
            leyendo = activo;
            if (!activo) return;
            Thread anterior = lector;
            if (anterior != null) anterior.Join(700);
            lock (intervalos) { nInt = 0; posInt = 0; }
            lector = new Thread(Leer);
            lector.IsBackground = true;
            lector.Priority = ThreadPriority.Highest;
            lector.Start();
        }

        void Leer()
        {
            N.HidD_FlushQueue(h);
            byte[] b = new byte[Math.Max(78, largoEntrada)];
            long antes = 0;
            while (leyendo && !cerrado)
            {
                int n;
                bool vencido;
                if (!Transferir(false, b, 400, out n, out vencido))
                {
                    if (vencido) { antes = 0; continue; }
                    Perdido();
                    return;
                }
                long ahora = Stopwatch.GetTimestamp();
                Entrada e = Protocolo.Leer(b, Bluetooth ? 78 : n);
                if (e == null) continue;
                Ultima = e;
                Postura.Paso(e);
                if (antes != 0)
                {
                    double ms = (ahora - antes) * 1000.0 / Stopwatch.Frequency;
                    lock (intervalos)
                    {
                        intervalos[posInt] = ms;
                        posInt = (posInt + 1) % MaxMuestras;
                        if (nInt < MaxMuestras) nInt++;
                    }
                }
                antes = ahora;
            }
        }

        /// <summary>Lee un solo paquete y suelta el mando: es lo único que se hace en segundo plano.</summary>
        public Entrada LeerUna()
        {
            if (leyendo) return Ultima;
            lock (lecturaSuelta)
            {
                if (cerrado) return null;
                N.HidD_FlushQueue(h);
                byte[] b = new byte[Math.Max(78, largoEntrada)];
                for (int i = 0; i < 3; i++)
                {
                    int n;
                    bool vencido;
                    if (!Transferir(false, b, 400, out n, out vencido))
                    {
                        if (!vencido) Perdido();
                        return null;
                    }
                    Entrada e = Protocolo.Leer(b, Bluetooth ? 78 : n);
                    if (e != null) { Ultima = e; return e; }
                }
                return null;
            }
        }

        /// <summary>
        /// Vigila el botón del micrófono mirando unas 25 veces por segundo en vez de leer los más de 500
        /// paquetes que manda el mando: basta para no perder una pulsación y apenas gasta.
        /// </summary>
        public void VigilarMicro(bool activo)
        {
            if (activo == vigilando || cerrado) return;
            vigilando = activo;
            int turno = ++turnoVigilante;
            if (!activo) return;
            vigilante = new Thread(delegate()
            {
                bool antes = true; // si ya estaba pulsado al empezar, no cuenta
                while (turno == turnoVigilante && !cerrado)
                {
                    Entrada e = LeerUna();
                    if (e != null)
                    {
                        bool ahora = (e.B2 & 4) != 0;
                        Action a = BotonMicro;
                        if (ahora && !antes && a != null) a();
                        antes = ahora;
                    }
                    Thread.Sleep(30);
                }
            });
            vigilante.IsBackground = true;
            vigilante.Start();
        }

        /// <summary>Corta la conexión Bluetooth; el DualSense se apaga al perderla. Por cable no se puede.</summary>
        public bool Apagar()
        {
            if (!Bluetooth || direccion == 0) return false;
            int tam = 4;
            IntPtr radio, busca = N.BluetoothFindFirstRadio(ref tam, out radio);
            if (busca == IntPtr.Zero) return false;
            bool ok = false;
            do
            {
                ulong dir = direccion;
                int n;
                if (!ok) ok = N.DeviceIoControl(radio, 0x41000C, ref dir, 8, IntPtr.Zero, 0, out n, IntPtr.Zero);
                N.CloseHandle(radio);
            }
            while (N.BluetoothFindNextRadio(busca, out radio));
            N.BluetoothFindRadioClose(busca);
            return ok;
        }

        public Medida Medir()
        {
            double[] c;
            lock (intervalos) { c = new double[nInt]; Array.Copy(intervalos, c, nInt); }
            Medida m = new Medida();
            m.Muestras = c.Length;
            if (c.Length == 0) return m;
            double s = 0;
            foreach (double x in c) s += x;
            Array.Sort(c);
            m.MediaMs = s / c.Length;
            m.P99Ms = c[(int)((c.Length - 1) * 0.99)];
            m.MaxMs = c[c.Length - 1];
            return m;
        }

        void Perdido()
        {
            if (cerrado) return;
            Dispose();
            Action a = Desconectado;
            if (a != null) a();
        }

        bool Transferir(bool escribir, byte[] datos, int espera)
        {
            int n; bool v;
            return Transferir(escribir, datos, espera, out n, out v);
        }

        bool Transferir(bool escribir, byte[] datos, int espera, out int n, out bool vencido)
        {
            n = 0; vencido = false;
            GCHandle pin = GCHandle.Alloc(datos, GCHandleType.Pinned);
            IntPtr ov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            ManualResetEvent ev = new ManualResetEvent(false);
            try
            {
                NativeOverlapped o = new NativeOverlapped();
                o.EventHandle = ev.SafeWaitHandle.DangerousGetHandle();
                Marshal.StructureToPtr(o, ov, false);
                bool ok = escribir
                    ? N.WriteFile(h, pin.AddrOfPinnedObject(), datos.Length, IntPtr.Zero, ov)
                    : N.ReadFile(h, pin.AddrOfPinnedObject(), datos.Length, IntPtr.Zero, ov);
                if (!ok && Marshal.GetLastWin32Error() != 997) return false;
                if (!ev.WaitOne(espera))
                {
                    N.CancelIoEx(h, ov);
                    // Hay que esperar a que termine de cancelarse antes de liberar la memoria.
                    if (N.GetOverlappedResult(h, ov, out n, true)) return true;
                    vencido = Marshal.GetLastWin32Error() == 995;
                    return false;
                }
                return N.GetOverlappedResult(h, ov, out n, false);
            }
            catch (ObjectDisposedException) { return false; }
            finally
            {
                ev.Close();
                Marshal.FreeHGlobal(ov);
                pin.Free();
            }
        }

        public void Dispose()
        {
            if (cerrado) return;
            cerrado = true;
            leyendo = false;
            hayDatos.Set();
            Thread yo = Thread.CurrentThread;
            if (lector != null && lector != yo) lector.Join(1500);
            if (escritor != null && escritor != yo) escritor.Join(1500);
            if (vigilante != null && vigilante != yo) vigilante.Join(1500);
            lock (lecturaSuelta) h.Dispose();
        }
    }

    static class N
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_INTERFACE { public int cbSize; public Guid Clase; public int Flags; public IntPtr Reservado; }
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, Version; }
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Resto;
        }

        [DllImport("bthprops.cpl", SetLastError = true)] public static extern IntPtr BluetoothFindFirstRadio(ref int tam, out IntPtr radio);
        [DllImport("bthprops.cpl", SetLastError = true)] public static extern bool BluetoothFindNextRadio(IntPtr f, out IntPtr radio);
        [DllImport("bthprops.cpl")] public static extern bool BluetoothFindRadioClose(IntPtr f);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(IntPtr h, uint c, ref ulong e, int ne, IntPtr s, int ns, out int n, IntPtr o);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS c);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
        [DllImport("hid.dll")] public static extern bool HidD_FlushQueue(SafeFileHandle h);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, string e, IntPtr w, int f);
        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr s, IntPtr i, ref Guid g, int n, ref SP_INTERFACE d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr s, ref SP_INTERFACE d, IntPtr b, int n, out int r, IntPtr i);
        [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(string n, uint a, int s, IntPtr sa, int c, uint f, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool ReadFile(SafeFileHandle h, IntPtr b, int n, IntPtr r, IntPtr o);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool WriteFile(SafeFileHandle h, IntPtr b, int n, IntPtr r, IntPtr o);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr o, out int n, bool w);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool CancelIoEx(SafeFileHandle h, IntPtr o);
    }
}
