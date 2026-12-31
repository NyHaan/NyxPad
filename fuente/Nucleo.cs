// Lo que sigue vivo junto al reloj: conexión, color, batería y apagado. La ventana se crea solo cuando se abre.
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace DualSenseApp
{
    class Nucleo
    {
        const int CadaLatido = 10; // segundos
        public readonly Ini Cfg = new Ini("ajustes.ini");
        public readonly Luces Luces = new Luces();
        public Mando Mando { get; private set; }
        public bool Pausado;
        public event Action<bool> Cambio; // true si se conectó o desconectó un mando

        readonly Dispatcher hilo = Dispatcher.CurrentDispatcher;
        readonly DetectorQuieto quieto = new DetectorQuieto();
        readonly AvisoBateria aviso = new AvisoBateria();
        readonly AhorroLuces ahorro = new AhorroLuces();
        readonly EstimadorBateria estimador = new EstimadorBateria();
        readonly Micro micro = new Micro();
        readonly DispatcherTimer latido, fijar, parpadeo, mirarMicro;
        readonly WF.NotifyIcon bandeja = new WF.NotifyIcon();
        readonly WF.MenuItem menuApagar, menuMicro;
        HwndSource oculto;
        Principal ventana;
        bool buscando, muestreando, silenciado, cambiandoMicro;
        int nLatido, nParpadeo;

        public Nucleo()
        {
            CargarLuces();
            latido = Reloj(CadaLatido * 1000, Latir);
            fijar = Reloj(1000, delegate { EnviarLuces(); });
            parpadeo = Reloj(700, Parpadear);
            mirarMicro = Reloj(2000, delegate { MirarMicro(); });

            estimador.MinPorTramo = Principal.Limitar(Cfg.Num("bat.minutos", 0), 240);
            estimador.Tramo = Math.Max(-1, Math.Min(10, Cfg.Num("bat.tramo", -1)));
            estimador.Segundos = Math.Max(0, Cfg.Num("bat.segundos", 0));
            estimador.Entero = Cfg.Num("bat.entero", 0) == 1;

            menuApagar = new WF.MenuItem("Apagar mando", delegate { Apagar(); });
            menuMicro = new WF.MenuItem("Silenciar micro", delegate { AlternarMicro(); });
            bandeja.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            bandeja.ContextMenu = new WF.ContextMenu(new WF.MenuItem[] {
                new WF.MenuItem("Abrir", delegate { Mostrar(); }), menuMicro, menuApagar, new WF.MenuItem("Salir", delegate { Salir(); }) });
            bandeja.MouseClick += delegate(object s, WF.MouseEventArgs e) { if (e.Button == WF.MouseButtons.Left) Mostrar(); };
        }

        /// <summary>Pone en marcha o para lo que dependa de los interruptores de la ventana.</summary>
        public void AplicarOpciones()
        {
            AjustarFijar();
            AjustarMicro();
            EnviarLuces();
        }

        public static DispatcherTimer Reloj(int ms, EventHandler h)
        {
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(ms);
            t.Tick += h;
            return t;
        }

        static double Ahora { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }

        public void Arrancar(bool enSegundoPlano)
        {
            // Ventana invisible: solo sirve para que Windows avise cuando se conecta o desconecta algo.
            HwndSourceParameters p = new HwndSourceParameters("DualSenseApp.Avisos", 0, 0);
            p.WindowStyle = unchecked((int)0x80000000);
            oculto = new HwndSource(p);
            oculto.AddHook(delegate(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool ok)
            {
                if (msg == 0x0219) Buscar();
                return IntPtr.Zero;
            });
            try { Sistema.CorregirInicio(); } catch (Exception e) { Debug.WriteLine(e); }
            Avisar(false);
            AplicarOpciones();
            bandeja.Visible = true;
            latido.Start();
            Buscar();
            if (enSegundoPlano) Aligerar(); else Mostrar();
        }

        public void Mostrar()
        {
            if (ventana == null) ventana = new Principal(this);
            ventana.Mostrar();
        }

        /// <summary>La ventana se ha cerrado: o se sigue junto al reloj sin ella, o se sale.</summary>
        public void VentanaCerrada()
        {
            ventana = null;
            if (Cfg.Num("bandeja", 0) != 1) { Salir(); return; }
            hilo.BeginInvoke(new Action(Aligerar), DispatcherPriority.ApplicationIdle);
        }

        void Aligerar()
        {
            if (ventana != null) return;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
        }

        public void Salir()
        {
            latido.Stop(); fijar.Stop(); parpadeo.Stop(); mirarMicro.Stop();
            if (micro.HaySilenciadosAqui) IntentarMicro(micro.Abrir); // no dejar el micro mudo sin nada que lo indique
            silenciado = false; nParpadeo = 0;
            GuardarBateria();
            bandeja.Dispose();
            Pausado = true;
            if (Mando != null) { Mando.Dispose(); }
            Application.Current.Shutdown();
        }

        // ---------- conexión ----------

        public void Buscar()
        {
            if (buscando || Pausado) return;
            buscando = true;
            Mando actual = Mando;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Mando nuevo = null;
                bool cambia = false;
                try
                {
                    string ruta = Mando.RutaPreferida();
                    cambia = actual == null ? ruta != null : ruta != actual.Ruta;
                    if (cambia)
                    {
                        if (actual != null) actual.Dispose();
                        if (ruta != null) nuevo = Mando.Abrir();
                    }
                }
                catch (Exception e) { Debug.WriteLine(e); }
                hilo.BeginInvoke(new Action(delegate
                {
                    buscando = false;
                    if (!cambia) return;
                    if (Pausado) { if (nuevo != null) nuevo.Dispose(); nuevo = null; }
                    Poner(nuevo);
                }));
            });
        }

        void Poner(Mando m)
        {
            Mando = m;
            quieto.Reiniciar();
            aviso.Reiniciar();
            ahorro.Reiniciar();
            estimador.Pausa();
            GuardarBateria();
            parpadeo.Stop(); nParpadeo = 0;
            if (m != null)
            {
                m.Desconectado += delegate { hilo.BeginInvoke(new Action(delegate { if (Mando == m) Poner(null); })); };
                m.BotonMicro += delegate { hilo.BeginInvoke(new Action(delegate { if (Mando == m) AlternarMicro(); })); };
                m.VigilarMicro(MicroActivo);
                m.Poner(LucesActuales());
                Muestrear();
            }
            Avisar(true);
        }

        public void Soltar()
        {
            Mando m = Mando;
            if (m != null) m.Dispose();
            Poner(null);
        }

        void Avisar(bool conexion)
        {
            Mando m = Mando;
            menuApagar.Enabled = m != null && m.Bluetooth;
            int b = m == null ? -1 : m.Ultima.Bateria;
            string queda = TiempoRestante;
            bandeja.Text = m == null ? "DualSense: no conectado" : "DualSense" + (b >= 0 ? ": batería " + b + " %" : "") + (queda == "" ? "" : ", " + queda);
            menuMicro.Visible = MicroActivo;
            menuMicro.Checked = silenciado;
            Action<bool> a = Cambio;
            if (a != null) a(conexion);
        }

        // ---------- batería y apagado ----------

        public int MinutosApagado { get { int m = Cfg.Num("apagar", 15); return m == 10 || m == 15 ? m : 0; } }

        public string TiempoRestante { get { return Mando == null || Mando.Ultima.Carga != 0 ? "" : estimador.Texto(); } }
        public bool Aprendiendo { get { return Mando != null && Mando.Ultima.Bateria >= 0 && Mando.Ultima.Carga == 0 && estimador.MinPorTramo == 0; } }

        void GuardarBateria()
        {
            Cfg.Poner("bat.minutos", estimador.MinPorTramo);
            Cfg.Poner("bat.tramo", estimador.Tramo);
            Cfg.Poner("bat.segundos", (int)estimador.Segundos);
            Cfg.Poner("bat.entero", estimador.Entero ? 1 : 0);
            try { Cfg.Guardar(); } catch (Exception e) { Debug.WriteLine(e); }
        }

        void Latir(object s, EventArgs a)
        {
            nLatido++;
            Buscar(); // por si Windows no avisó
            // Para saber si está quieto se mira cada 10 s; si solo interesa la batería, una vez por minuto.
            if (MinutosApagado > 0 || nLatido % 6 == 0) Muestrear();
            if (nLatido % 30 == 0 && Mando != null) GuardarBateria(); // cada 5 minutos, por si el PC se apaga de golpe
        }

        void Muestrear()
        {
            Mando m = Mando;
            if (m == null || muestreando) return;
            muestreando = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Entrada e = m.LeerUna();
                hilo.BeginInvoke(new Action(delegate
                {
                    muestreando = false;
                    if (e == null || m != Mando) return;
                    if (estimador.Muestra(e, Ahora)) GuardarBateria();
                    bool suave = ahorro.Activo;
                    ahorro.Muestra(e);
                    if (ahorro.Activo != suave) EnviarLuces();
                    Avisar(false);
                    if (aviso.Muestra(e, Ahora) && Cfg.Num("avisar", 1) == 1) { nParpadeo = 1; Parpadear(null, null); parpadeo.Start(); }
                    if (quieto.Muestra(e, Ahora, m.Bluetooth ? MinutosApagado : 0)) { quieto.Reiniciar(); Apagar(); }
                }));
            });
        }

        void Parpadear(object s, EventArgs a)
        {
            if (Mando == null || nParpadeo > 10) { parpadeo.Stop(); nParpadeo = 0; EnviarLuces(); return; }
            Luces l = LucesActuales();
            l.R = (byte)(nParpadeo % 2 == 1 ? 255 : 0); l.G = 0; l.B = 0;
            nParpadeo++;
            Mando.Poner(l);
        }

        public void Apagar()
        {
            Mando m = Mando;
            if (m == null) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (m.Apagar()) return;
                hilo.BeginInvoke(new Action(delegate
                {
                    bandeja.ShowBalloonTip(5000, "DualSense", "No se pudo apagar el mando. Mantén pulsado PS unos 10 segundos.", WF.ToolTipIcon.Warning);
                }));
            });
        }

        // ---------- luces ----------

        void CargarLuces()
        {
            Color c;
            if (!Principal.LeerHex(Cfg.Texto("color", "#0050FF"), out c)) c = Color.FromRgb(0, 80, 255);
            double v = Principal.Limitar(Cfg.Num("brillo", 100), 100) / 100.0;
            Luces.R = (byte)Math.Round(c.R * v); Luces.G = (byte)Math.Round(c.G * v); Luces.B = (byte)Math.Round(c.B * v);
            Luces.Jugador = Principal.Limitar(Cfg.Num("jugador", 1), 5);
            Luces.BrilloJugador = Principal.Limitar(Cfg.Num("brillojugador", 1), 2);
            Luces.Micro = Principal.Limitar(Cfg.Num("micro", 0), 2);
        }

        public void EnviarLuces()
        {
            if (Mando != null && nParpadeo == 0) Mando.Poner(LucesActuales());
        }

        /// <summary>Lo que se ve de verdad en el mando: con el ahorro de batería y el silencio aplicados.</summary>
        public Luces LucesActuales()
        {
            Luces l = Luces.Copia();
            if (ahorro.Activo && Cfg.Num("ahorro", 1) == 1)
            {
                l.R = (byte)(l.R * 3 / 10); l.G = (byte)(l.G * 3 / 10); l.B = (byte)(l.B * 3 / 10);
                l.BrilloJugador = 2;
            }
            if (MicroActivo) l.Micro = silenciado ? 1 : 0;
            return l;
        }

        // ---------- micrófono ----------

        public bool MicroActivo { get { return Cfg.Num("silencio", 0) == 1; } }

        void AjustarMicro()
        {
            bool si = MicroActivo;
            if (Mando != null) Mando.VigilarMicro(si);
            if (si == mirarMicro.IsEnabled) return;
            if (si) { mirarMicro.Start(); MirarMicro(); return; }
            mirarMicro.Stop();
            if (micro.HaySilenciadosAqui) IntentarMicro(micro.Abrir);
            silenciado = false;
            Avisar(false);
        }

        bool IntentarMicro(Action hacer)
        {
            try { hacer(); return true; }
            catch (Exception e) { Debug.WriteLine(e); return false; } // un micro puede desaparecer a mitad de la llamada
        }

        void AlternarMicro() { if (MicroActivo) TrabajarMicro(true); }

        /// <summary>Comprueba el estado real, por si se cambió desde Windows o se conectó otro micro.</summary>
        void MirarMicro() { TrabajarMicro(false); }

        void TrabajarMicro(bool alternar)
        {
            if (cambiandoMicro) { if (alternar) hilo.BeginInvoke(new Action(delegate { TrabajarMicro(true); }), DispatcherPriority.Background); return; }
            cambiandoMicro = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool? estado = null;
                bool bien = IntentarMicro(delegate
                {
                    estado = Micro.Silenciado();
                    if (!alternar || estado == null) return;
                    if (estado == true) micro.Abrir(); else micro.Silenciar();
                    estado = Micro.Silenciado();
                });
                hilo.BeginInvoke(new Action(delegate
                {
                    cambiandoMicro = false;
                    if (!MicroActivo) { if (micro.HaySilenciadosAqui) IntentarMicro(micro.Abrir); return; }
                    if (alternar && (!bien || estado == null))
                        bandeja.ShowBalloonTip(4000, "DualSense", estado == null && bien ? "Windows no tiene ningún micrófono activo." : "No se pudo cambiar el micrófono.", WF.ToolTipIcon.Warning);
                    bool ahora = bien && estado == true;
                    if (ahora == silenciado) return;
                    silenciado = ahora;
                    EnviarLuces();
                    Avisar(false);
                }));
            });
        }

        void AjustarFijar()
        {
            if (Cfg.Num("fijar", 0) == 1) fijar.Start(); else fijar.Stop();
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
    }
}
