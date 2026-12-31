// Drivers y ahorro de energía de Windows. Las funciones "Admin*" se ejecutan en un proceso elevado aparte.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace DualSenseApp
{
    public class Ini
    {
        readonly string ruta;
        readonly SortedDictionary<string, string> v = new SortedDictionary<string, string>();
        public Ini(string archivo)
        {
            ruta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, archivo);
            if (!File.Exists(ruta)) return;
            foreach (string l in File.ReadAllLines(ruta))
            {
                int i = l.IndexOf('=');
                if (i > 0) v[l.Substring(0, i)] = l.Substring(i + 1);
            }
        }
        public bool Tiene(string k) { return v.ContainsKey(k); }
        public string Texto(string k, string def) { string s; return v.TryGetValue(k, out s) ? s : def; }
        public int Num(string k, int def) { int n; return int.TryParse(Texto(k, ""), out n) ? n : def; }
        public void Poner(string k, object x) { v[k] = Convert.ToString(x); }
        public IEnumerable<KeyValuePair<string, string>> Todo { get { return v; } }
        public void Guardar()
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> p in v) sb.AppendLine(p.Key + "=" + p.Value);
            File.WriteAllText(ruta, sb.ToString());
        }
        public void Borrar() { v.Clear(); if (File.Exists(ruta)) File.Delete(ruta); }
    }

    public class Dispositivo
    {
        public string Id, Nombre, Driver, Problema;
        public bool Bien { get { return Problema == null; } }
    }

    public class Diagnostico
    {
        public List<Dispositivo> Lista = new List<Dispositivo>();
        public List<string> Avisos = new List<string>();
    }

    public static class Sistema
    {
        const string ArchivoEstado = "energia-original.ini";
        static Guid gUsb = new Guid("2a737441-1930-4402-8d77-b2bebba308a3");
        static Guid gSusp = new Guid("48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
        static readonly Regex EsMando = new Regex(@"VID(_|&0002)054C[&_]PID[_&](0CE6|0DF2)", RegexOptions.IgnoreCase);

        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr r, out IntPtr g);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr r, ref Guid s, ref Guid b, ref Guid c, out uint v);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr r, ref Guid s, ref Guid b, ref Guid c, out uint v);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr r, ref Guid s, ref Guid b, ref Guid c, uint v);
        [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr r, ref Guid s, ref Guid b, ref Guid c, uint v);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr r, ref Guid s);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        static Guid PlanActivo()
        {
            IntPtr p;
            if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) throw new InvalidOperationException("No se pudo leer el plan de energía.");
            Guid g = (Guid)Marshal.PtrToStructure(p, typeof(Guid));
            LocalFree(p);
            return g;
        }

        static void LeerSuspension(Guid plan, out uint ac, out uint dc)
        {
            if (PowerReadACValueIndex(IntPtr.Zero, ref plan, ref gUsb, ref gSusp, out ac) != 0) ac = 1;
            if (PowerReadDCValueIndex(IntPtr.Zero, ref plan, ref gUsb, ref gSusp, out dc) != 0) dc = 1;
        }

        static void EscribirSuspension(Guid plan, uint ac, uint dc)
        {
            uint a = PowerWriteACValueIndex(IntPtr.Zero, ref plan, ref gUsb, ref gSusp, ac);
            uint b = PowerWriteDCValueIndex(IntPtr.Zero, ref plan, ref gUsb, ref gSusp, dc);
            if (a != 0 || b != 0) throw new InvalidOperationException("Windows no dejó cambiar el plan de energía.");
            if (plan == PlanActivo()) PowerSetActiveScheme(IntPtr.Zero, ref plan);
        }

        public static bool SuspensionUsbActiva()
        {
            uint ac, dc;
            LeerSuspension(PlanActivo(), out ac, out dc);
            return ac != 0 || dc != 0;
        }

        /// <summary>Dispositivos a los que ya se quitó el ahorro de energía (según lo guardado).</summary>
        public static bool AhorroQuitado(bool mando)
        {
            foreach (KeyValuePair<string, string> p in new Ini(ArchivoEstado).Todo)
                if (p.Key.StartsWith("disp:") && EsMando.IsMatch(p.Key) == mando) return true;
            return false;
        }

        public static bool SePuedeDeshacer() { return new Ini(ArchivoEstado).Tiene("plan"); }

        // ---------- proceso elevado ----------

        public static void AdminQuitarAhorro()
        {
            Ini e = new Ini(ArchivoEstado);
            Guid plan = PlanActivo();
            uint ac, dc;
            LeerSuspension(plan, out ac, out dc);
            if (!e.Tiene("plan"))   // no pisar los valores originales si se pulsa dos veces
            {
                e.Poner("plan", plan); e.Poner("ac", ac); e.Poner("dc", dc);
                e.Guardar();
            }
            EscribirSuspension(plan, 0, 0);

            HashSet<string> bt = AdaptadoresBluetooth();
            foreach (ManagementObject mo in Consulta(@"root\wmi", "SELECT * FROM MSPower_DeviceEnable"))
            {
                string id = (string)mo["InstanceName"];
                string limpio = Regex.Replace(id, @"_\d+$", "").ToUpperInvariant();
                if (!EsMando.IsMatch(id) && !bt.Contains(limpio)) continue;
                if (!(bool)mo["Enable"] && !e.Tiene("disp:" + limpio)) { e.Poner("disp:" + limpio, 0); continue; }
                if (!e.Tiene("disp:" + limpio)) e.Poner("disp:" + limpio, 1);
                mo["Enable"] = false;
                mo.Put();
            }
            e.Guardar();
        }

        public static void AdminDeshacer()
        {
            Ini e = new Ini(ArchivoEstado);
            if (!e.Tiene("plan")) return;
            EscribirSuspension(new Guid(e.Texto("plan", "")), e.Num("ac", 1) == 0 ? 0u : 1u, e.Num("dc", 1) == 0 ? 0u : 1u);
            foreach (ManagementObject mo in Consulta(@"root\wmi", "SELECT * FROM MSPower_DeviceEnable"))
            {
                string limpio = Regex.Replace((string)mo["InstanceName"], @"_\d+$", "").ToUpperInvariant();
                if (e.Num("disp:" + limpio, 0) != 1) continue;
                mo["Enable"] = true;
                mo.Put();
            }
            e.Borrar();
        }

        public static void AdminReparar()
        {
            List<string> usb = new List<string>(), bt = new List<string>();
            foreach (Dispositivo d in DispositivosDelMando(false))
            {
                string id = d.Id.ToUpperInvariant();
                if (id.StartsWith("USB\\") && id.IndexOf("&MI_") < 0) usb.Add(d.Id);
                if (id.StartsWith("BTHENUM\\{00001124")) bt.Add(d.Id);
            }
            if (usb.Count + bt.Count == 0) throw new InvalidOperationException("El mando no está conectado.");
            // Por cable se quita y Windows lo instala de cero. Por Bluetooth solo se reinicia, para no perder el emparejado.
            foreach (string id in usb) Pnputil("/remove-device \"" + id + "\" /subtree");
            foreach (string id in bt) Pnputil("/restart-device \"" + id + "\"");
            Pnputil("/scan-devices");
            Thread.Sleep(4000);
        }

        static void Pnputil(string args)
        {
            ProcessStartInfo p = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), args);
            p.UseShellExecute = false; p.CreateNoWindow = true;
            using (Process x = Process.Start(p))
            {
                x.WaitForExit();
                if (x.ExitCode != 0 && x.ExitCode != 3010 && x.ExitCode != 259)
                    throw new InvalidOperationException("pnputil devolvió el código " + x.ExitCode + ".");
            }
        }

        // ---------- diagnóstico ----------

        static IEnumerable<ManagementObject> Consulta(string ambito, string q)
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(ambito, q))
            using (ManagementObjectCollection c = s.Get())
                foreach (ManagementObject o in c) yield return o;
        }

        static HashSet<string> AdaptadoresBluetooth()
        {
            HashSet<string> r = new HashSet<string>();
            foreach (ManagementObject o in Consulta(@"root\cimv2", "SELECT DeviceID FROM Win32_PnPEntity WHERE PNPClass='Bluetooth'"))
            {
                string id = ((string)o["DeviceID"]).ToUpperInvariant();
                if (id.StartsWith("USB\\") || id.StartsWith("PCI\\")) r.Add(id);
            }
            return r;
        }

        static List<Dispositivo> DispositivosDelMando(bool conDriver)
        {
            List<Dispositivo> l = new List<Dispositivo>();
            foreach (ManagementObject o in Consulta(@"root\cimv2", "SELECT DeviceID,Name,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE DeviceID LIKE '%054C%'"))
            {
                Dispositivo d = new Dispositivo();
                d.Id = (string)o["DeviceID"];
                if (!EsMando.IsMatch(d.Id)) continue;
                d.Nombre = Descripcion(d.Id, (string)o["Name"]);
                uint error = Convert.ToUInt32(o["ConfigManagerErrorCode"] ?? 0u);
                if (error == 22) d.Problema = "Está deshabilitado";
                else if (error == 28) d.Problema = "Le falta el driver";
                else if (error != 0) d.Problema = "Windows da el error " + error;
                l.Add(d);
            }
            if (conDriver)
                foreach (Dispositivo d in l)
                {
                    string prov, version;
                    if (!DatosDriver(d.Id, out prov, out version)) continue;
                    d.Driver = prov + " " + version;
                    if (d.Bien && prov != "Microsoft") d.Problema = "Usa un driver que no es el de Windows (" + prov + ")";
                }
            return l;
        }

        /// <summary>Lee el driver del registro: Win32_PnPSignedDriver da lo mismo, pero tarda muchos segundos.</summary>
        static bool DatosDriver(string id, out string prov, out string version)
        {
            prov = version = null;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id))
            {
                string clave = k == null ? null : k.GetValue("Driver") as string;
                if (clave == null) return false;
                using (RegistryKey c = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + clave))
                {
                    if (c == null) return false;
                    prov = c.GetValue("ProviderName") as string;
                    version = c.GetValue("DriverVersion") as string;
                    return prov != null;
                }
            }
        }

        static string Descripcion(string id, string nombre)
        {
            string s = id.ToUpperInvariant();
            if (s.StartsWith("USB\\") && s.IndexOf("&MI_") < 0) return "Conexión USB del mando";
            if (s.StartsWith("USB\\") && s.IndexOf("&MI_00") > 0) return "Altavoz y micrófono del mando";
            if (s.StartsWith("USB\\")) return "Datos del mando por cable";
            if (s.StartsWith("BTHENUM\\")) return "Datos del mando por Bluetooth";
            if (s.StartsWith("HID\\")) return "Botones, sticks y luces";
            return nombre;
        }

        public static Diagnostico Diagnosticar()
        {
            Diagnostico r = new Diagnostico();
            r.Lista = DispositivosDelMando(true);
            foreach (Dispositivo d in r.Lista)
                foreach (string f in Filtros(@"SYSTEM\CurrentControlSet\Enum\" + d.Id))
                    r.Avisos.Add("«" + d.Nombre + "» tiene un filtro añadido: " + f + ".");
            foreach (string f in Filtros(@"SYSTEM\CurrentControlSet\Control\Class\{745a17a0-74d3-11d0-b6fe-00a0c90f57da}"))
                r.Avisos.Add(f.Equals("HidHide", StringComparison.OrdinalIgnoreCase)
                    ? "HidHide está instalado y puede ocultar el mando a los juegos."
                    : "Hay un filtro añadido a todos los mandos y teclados: " + f + ".");
            foreach (string n in new string[] { "DS4Windows", "DSX", "reWASD", "BetterJoy" })
                if (Process.GetProcessesByName(n).Length > 0) r.Avisos.Add(n + " está abierto: puede cambiar el color y sumar retardo.");
            return r;
        }

        static string[] Filtros(string clave)
        {
            List<string> r = new List<string>();
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(clave))
                    if (k != null)
                        foreach (string v in new string[] { "UpperFilters", "LowerFilters" })
                        {
                            string[] a = k.GetValue(v) as string[];
                            if (a != null) foreach (string s in a) if (s.Trim() != "") r.Add(s);
                        }
            }
            catch (System.Security.SecurityException) { }
            return r.ToArray();
        }

        public static bool SteamAbierto() { return Process.GetProcessesByName("steam").Length > 0; }

        // ---------- inicio con Windows ----------

        const string ClaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool IniciaConWindows()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ClaveRun)) return k != null && k.GetValue("DualSenseApp") != null;
        }
        /// <summary>Si se movió la carpeta, el inicio con Windows apunta a un archivo que ya no existe: se actualiza.</summary>
        public static void CorregirInicio()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ClaveRun))
            {
                string v = k == null ? null : k.GetValue("DualSenseApp") as string;
                if (v == null) return;
                string[] partes = v.Split('"');
                if (partes.Length > 1 && File.Exists(partes[1])) return;
            }
            PonerInicio(true);
        }

        public static void PonerInicio(bool si)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ClaveRun))
                if (si) k.SetValue("DualSenseApp", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --bandeja");
                else k.DeleteValue("DualSenseApp", false);
        }
    }
}
