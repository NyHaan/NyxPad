using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("DualSense")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace DualSenseApp
{
    static class Programa
    {
        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length == 2 && a[0] == "--admin") return Admin(a[1]);
            bool primero;
            using (Mutex m = new Mutex(true, "Local\\DualSenseApp", out primero))
            using (EventWaitHandle ver = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DualSenseApp.Ver"))
            {
                if (!primero) { ver.Set(); return 0; }
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly; // ventana sencilla: ahorra la memoria de la gráfica
                Nucleo n = new Nucleo();
                ThreadPool.RegisterWaitForSingleObject(ver, delegate { app.Dispatcher.BeginInvoke(new Action(n.Mostrar)); }, null, -1, false);
                n.Arrancar(a.Length > 0 && a[0] == "--bandeja");
                app.Run();
                return 0;
            }
        }

        static int Admin(string que)
        {
            try
            {
                if (que == "quitar") Sistema.AdminQuitarAhorro();
                else if (que == "deshacer") Sistema.AdminDeshacer();
                else if (que == "reparar") Sistema.AdminReparar();
                else return 2;
                return 0;
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "DualSense", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }
    }

    class Principal
    {
        static readonly Brush Bien = Pincel("#C9CDDB"), Ambar = Pincel("#E9B872"), Tenue = Pincel("#9DA0AE"), Contorno = Pincel("#5A5C68"), Rojo = Pincel("#FF6A5E");
        readonly Window w;
        readonly Nucleo nuc;
        readonly Ini cfg;
        readonly Luces luces;
        Mando mando { get { return nuc.Mando; } }
        readonly DispatcherTimer rapido, lento, guardar;
        DibujoMando dibujo;
        double tono, sat; // 0..1
        bool cargando = true, arrastrando;
        int tic;

        T Q<T>(string n) where T : class { return (T)w.FindName(n); }
        static Brush Pincel(string s) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }

        public Principal(Nucleo nucleo)
        {
            nuc = nucleo; cfg = nuc.Cfg; luces = nuc.Luces;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Ventana.xaml")) w = (Window)XamlReader.Load(s);
            rapido = Nucleo.Reloj(33, Refrescar);
            lento = Nucleo.Reloj(1000, CadaSegundo);
            guardar = Nucleo.Reloj(600, delegate { guardar.Stop(); Guardar(); });
            Q<Rectangle>("Grano").Fill = Ornamentos.Grano();
            Q<Image>("Escena").Source = Ornamentos.Escena(w);
            Q<System.Windows.Shapes.Path>("Resplandor").Data = new RectangleGeometry(new Rect(0, 0, 460, 690));
            Q<Image>("MarcoPanel").Source = Ornamentos.Marco(w, 600, 690);
            Q<Image>("Filete").Source = Ornamentos.Filete(w, 500);
            dibujo = new DibujoMando(Q<Canvas>("Dibujo"));
            CrearPrueba();
            for (int i = 0; i < 10; i++)
            {
                // El mando informa de la batería de 10 en 10: un rombo por tramo
                System.Windows.Shapes.Path b = new System.Windows.Shapes.Path();
                b.Data = Geometry.Parse("M 8,0 L 16,10 L 8,20 L 0,10 Z"); b.HorizontalAlignment = HorizontalAlignment.Center;
                Q<System.Windows.Controls.Primitives.UniformGrid>("Barra").Children.Add(b);
            }
            Q<Button>("BtnMinimizar").Click += delegate { w.WindowState = WindowState.Minimized; };
            Q<Button>("BtnCerrar").Click += delegate { w.Close(); };
            CrearLuces();
            foreach (string n in new string[] { "Luces", "Latencia", "Drivers", "Prueba", "Opciones" })
            {
                string pag = n;
                Q<RadioButton>("Nav" + n).Checked += delegate { VerPagina(pag); };
            }
            Q<Button>("BtnAhorro").Click += delegate { Elevar("quitar", "LatMensaje", "Listo: ahorro de energía quitado.", false); };
            Q<Button>("BtnDeshacer").Click += delegate { Elevar("deshacer", "LatMensaje", "Listo: todo como estaba antes.", false); };
            Q<Button>("BtnComprobar").Click += delegate { Q<TextBlock>("DrvMensaje").Text = ""; Diagnosticar(); };
            Q<Button>("BtnReparar").Click += delegate
            {
                if (MessageBox.Show(w, "Se quitará el mando de Windows y se instalará de nuevo. Se desconectará unos segundos; cierra antes cualquier juego.\n\n¿Continuar?", "Reinstalar drivers", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                    Elevar("reparar", "DrvMensaje", "Listo: drivers reinstalados.", true);
            };
            Q<Button>("BtnFirmware").Click += delegate { Process.Start("https://controller.dl.playstation.net/controller/lang/es/2100004.html"); };
            Q<Button>("BtnFuerte").Click += delegate { Vibrar(220, 0); };
            Q<Button>("BtnSuave").Click += delegate { Vibrar(0, 200); };
            Q<Button>("BtnApagar").Click += delegate { nuc.Apagar(); };
            w.Closed += Cerrada;
            w.IsVisibleChanged += delegate { AjustarLectura(); };
            w.StateChanged += delegate { AjustarLectura(); };
            nuc.Cambio += AlCambiar;
            MostrarConexion();
            lento.Start();
        }

        public void Mostrar()
        {
            w.Show();
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
        }

        // ---------- conexión ----------

        void AlCambiar(bool conexion)
        {
            MostrarConexion();
            if (!conexion) return;
            AjustarLectura();
            if (Visible("PagDrivers")) Diagnosticar();
        }

        void AjustarLectura()
        {
            // Solo se leen los botones con la ventana a la vista: en segundo plano la app no hace nada.
            bool ver = w.IsVisible && w.WindowState != WindowState.Minimized;
            if (mando != null) mando.LeerEntrada(ver);
            if (ver) rapido.Start(); else rapido.Stop();
        }

        void MostrarConexion()
        {
            Q<TextBlock>("Conexion").Text = mando == null ? "Mando no conectado" : mando.Bluetooth ? "Conectado por Bluetooth" : "Conectado por cable";
            Entrada e = mando == null ? new Entrada() : mando.Ultima;
            int bat = e.Bateria;
            Q<TextBlock>("Bateria").Text = bat < 0 ? "–" : bat + " %";
            string t = nuc.TiempoRestante;
            Q<TextBlock>("Tiempo").Text = mando == null ? "Enchúfalo por USB o conéctalo por Bluetooth"
                : e.Carga == 2 ? "Carga completa" : e.Carga == 1 ? "Cargando"
                : t != "" ? char.ToUpper(t[0]) + t.Substring(1) : nuc.Aprendiendo ? "Calculando cuánto dura" : "";
            UIElementCollection tramos = Q<System.Windows.Controls.Primitives.UniformGrid>("Barra").Children;
            Brush lleno = bat <= AvisoBateria.Limite && e.Carga == 0 ? Rojo : Bien;
            for (int i = 0; i < 10; i++)
            {
                Shape s = (Shape)tramos[i];
                s.Fill = i * 10 < bat ? lleno : Brushes.Transparent;
                s.Stroke = i * 10 < bat ? lleno : Contorno;
            }
            Q<System.Windows.Shapes.Path>("Resplandor").Opacity = mando != null ? 1 : 0.35;
            dibujo.Encender(nuc.LucesActuales(), mando != null, (Brush)w.Resources["Acento"]);
            foreach (string n in new string[] { "BtnFuerte", "BtnSuave", "BtnReparar" }) Q<Button>(n).IsEnabled = mando != null;
            Q<Button>("BtnApagar").Visibility = mando != null && mando.Bluetooth ? Visibility.Visible : Visibility.Collapsed;
        }

        void CadaSegundo(object s, EventArgs a)
        {
            tic++;
            if (w.IsVisible) MostrarConexion();
            if (tic % 3 == 0 && Visible("PagLuces")) AvisarSteam();
        }

        // ---------- luces ----------

        void CrearLuces()
        {
            Color c;
            if (!LeerHex(cfg.Texto("color", "#0050FF"), out c)) c = Color.FromRgb(0, 80, 255);
            AHsv(c);
            luces.Jugador = Limitar(cfg.Num("jugador", 1), 5);
            luces.BrilloJugador = Limitar(cfg.Num("brillojugador", 1), 2);
            luces.Micro = Limitar(cfg.Num("micro", 0), 2);
            Slider br = Q<Slider>("Brillo");
            br.Value = Limitar(cfg.Num("brillo", 100), 100);
            br.ValueChanged += delegate { Aplicar(true); };

            string[] nombres = { "Rojo", "Naranja", "Amarillo", "Verde", "Turquesa", "Azul", "Violeta", "Rosa", "Blanco" };
            string[] hex = { "#FF0000", "#FF5000", "#FFC800", "#00FF28", "#00FFC8", "#0050FF", "#7800FF", "#FF0078", "#FFFFFF" };
            for (int i = 0; i < hex.Length; i++)
            {
                Color k = (Color)ColorConverter.ConvertFromString(hex[i]);
                Button b = new Button();
                b.Style = (Style)w.Resources["Muestra"];
                b.Margin = new Thickness(0, 0, i == hex.Length - 1 ? 0 : 14.5, 0);
                b.Background = new SolidColorBrush(k); b.ToolTip = nombres[i];
                AutomationProperties.SetName(b, nombres[i]);
                b.Click += delegate { AHsv(k); Aplicar(true); };
                Q<WrapPanel>("Muestras").Children.Add(b);
            }

            Grid campo = Q<Grid>("Campo");
            campo.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { arrastrando = true; campo.CaptureMouse(); Elegir(e.GetPosition(campo)); };
            campo.MouseMove += delegate(object s, MouseEventArgs e) { if (arrastrando) Elegir(e.GetPosition(campo)); };
            campo.MouseLeftButtonUp += delegate { arrastrando = false; campo.ReleaseMouseCapture(); };
            campo.LostMouseCapture += delegate { arrastrando = false; };
            campo.SizeChanged += delegate { MoverCursor(); };

            TextBox h = Q<TextBox>("Hex");
            h.TextChanged += delegate
            {
                Color k;
                if (cargando || !h.IsKeyboardFocused || !LeerHex(h.Text, out k)) return;
                AHsv(k); Aplicar(false);
            };
            h.LostKeyboardFocus += delegate { Aplicar(true); };

            Opciones(Q<WrapPanel>("Jugador"), new string[] { "No", "1", "2", "3", "4", "5" }, luces.Jugador, delegate(int i) { luces.Jugador = i; });
            Opciones(Q<StackPanel>("BrilloJug"), new string[] { "Alto", "Medio", "Bajo" }, luces.BrilloJugador, delegate(int i) { luces.BrilloJugador = i; });
            Opciones(Q<StackPanel>("Micro"), new string[] { "No", "Fija", "Pulso" }, luces.Micro, delegate(int i) { luces.Micro = i; });

            CheckBox fijar = Q<CheckBox>("Fijar"), inicio = Q<CheckBox>("Inicio"), ban = Q<CheckBox>("Bandeja"), avisar = Q<CheckBox>("Avisar"), ahorro = Q<CheckBox>("Ahorro"), silencio = Q<CheckBox>("Silencio");
            fijar.IsChecked = cfg.Num("fijar", 0) == 1;
            ban.IsChecked = cfg.Num("bandeja", 0) == 1;
            inicio.IsChecked = Sistema.IniciaConWindows();
            avisar.IsChecked = cfg.Num("avisar", 1) == 1;
            AlMarcar(avisar, delegate { Guardar(); });
            ahorro.IsChecked = cfg.Num("ahorro", 1) == 1;
            AlMarcar(ahorro, delegate { Guardar(); });
            silencio.IsChecked = nuc.MicroActivo;
            AlMarcar(silencio, delegate { Guardar(); MostrarLuzMicro(); });
            MostrarLuzMicro();
            int[] minutos = { 0, 10, 15 };
            Opciones(Q<StackPanel>("Apagado"), new string[] { "No", "10 min", "15 min" }, Array.IndexOf(minutos, nuc.MinutosApagado), delegate(int i) { cfg.Poner("apagar", minutos[i]); });
            AlMarcar(fijar, delegate { Guardar(); });
            AlMarcar(ban, delegate { Guardar(); });
            AlMarcar(inicio, delegate { Sistema.PonerInicio(inicio.IsChecked == true); });
            cargando = false;
            Aplicar(true);
            AvisarSteam();
        }

        /// <summary>No se usa Click: con lectores de pantalla y otras ayudas la casilla cambia sin que haya clic.</summary>
        static void AlMarcar(CheckBox c, Action hacer)
        {
            c.Checked += delegate { hacer(); };
            c.Unchecked += delegate { hacer(); };
        }

        void MostrarLuzMicro()
        {
            Q<StackPanel>("Micro").IsEnabled = !nuc.MicroActivo;
            Q<StackPanel>("Micro").Opacity = nuc.MicroActivo ? 0.45 : 1;
            Q<TextBlock>("MicroTxt").Text = nuc.MicroActivo ? "Luz del micrófono (indica el silencio)" : "Luz del micrófono";
        }

        public static int Limitar(int v, int max) { return Math.Max(0, Math.Min(max, v)); }

        void Opciones(Panel p, string[] textos, int elegido, Action<int> al)
        {
            for (int i = 0; i < textos.Length; i++)
            {
                int k = i;
                RadioButton r = new RadioButton();
                r.Style = (Style)w.Resources["Op"];
                r.GroupName = p.Name; r.Content = textos[i]; r.IsChecked = i == elegido;
                r.Checked += delegate { al(k); Aplicar(true); };
                p.Children.Add(r);
            }
        }

        void Elegir(Point p)
        {
            Grid c = Q<Grid>("Campo");
            tono = Math.Max(0, Math.Min(1, p.X / c.ActualWidth));
            sat = 1 - Math.Max(0, Math.Min(1, p.Y / c.ActualHeight));
            Aplicar(true);
        }

        void MoverCursor()
        {
            Grid c = Q<Grid>("Campo");
            Shape e = Q<Shape>("Cursor");
            Canvas.SetLeft(e, tono * c.ActualWidth - 13);
            Canvas.SetTop(e, (1 - sat) * c.ActualHeight - 13);
        }

        public static bool LeerHex(string s, out Color c)
        {
            c = Colors.Black;
            Match m = Regex.Match(s.Trim(), "^#?([0-9a-fA-F]{6})$");
            if (!m.Success) return false;
            int v = int.Parse(m.Groups[1].Value, NumberStyles.HexNumber);
            c = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        /// <summary>Toma tono y saturación de un color; la intensidad la decide siempre el control de brillo.</summary>
        void AHsv(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), d = max - Math.Min(r, Math.Min(g, b));
            sat = max <= 0 ? 0 : d / max;
            if (d <= 0) return;
            double t = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
            tono = ((t / 6) % 1 + 1) % 1;
        }

        static Color DeHsv(double h, double s, double v)
        {
            double x = (h % 1) * 6;
            int i = (int)x;
            double f = x - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
            double r, g, b;
            switch (i)
            {
                case 0: r = v; g = t; b = p; break;
                case 1: r = q; g = v; b = p; break;
                case 2: r = p; g = v; b = t; break;
                case 3: r = p; g = q; b = v; break;
                case 4: r = t; g = p; b = v; break;
                default: r = v; g = p; b = q; break;
            }
            return Color.FromRgb((byte)Math.Round(r * 255), (byte)Math.Round(g * 255), (byte)Math.Round(b * 255));
        }

        static string AHex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        void Aplicar(bool ponerHex)
        {
            if (cargando) return;
            double v = Q<Slider>("Brillo").Value / 100;
            Color puro = DeHsv(tono, sat, 1), c = DeHsv(tono, sat, v);
            luces.R = c.R; luces.G = c.G; luces.B = c.B;
            Tenir(puro);
            LinearGradientBrush pista = new LinearGradientBrush(DeHsv(tono, sat, 0.12), puro, 0);
            Q<Slider>("Brillo").Background = pista;
            foreach (Button m in Q<WrapPanel>("Muestras").Children) m.Tag = ((SolidColorBrush)m.Background).Color == puro ? "si" : null;
            Q<Shape>("Cursor").Fill = new SolidColorBrush(puro);
            Q<TextBlock>("BrilloTxt").Text = Math.Round(v * 100) + " %";
            if (ponerHex) Q<TextBox>("Hex").Text = AHex(puro);
            MoverCursor();
            nuc.EnviarLuces();
            MostrarConexion();
            guardar.Stop(); guardar.Start();
        }

        /// <summary>El color del mando solo aparece en su luz, en el resplandor de detrás y en los botones pulsados.</summary>
        void Tenir(Color c)
        {
            w.Resources["Acento"] = new SolidColorBrush(c);
            RadialGradientBrush h = new RadialGradientBrush();
            h.MappingMode = BrushMappingMode.Absolute;
            h.GradientOrigin = h.Center = new Point(230, 320); h.RadiusX = 228; h.RadiusY = 250;
            h.GradientStops.Add(new GradientStop(Color.FromArgb(150, c.R, c.G, c.B), 0));
            h.GradientStops.Add(new GradientStop(Color.FromArgb(66, c.R, c.G, c.B), 0.45));
            h.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            w.Resources["Halo"] = h;
        }

        void Guardar()
        {
            cfg.Poner("color", AHex(DeHsv(tono, sat, 1)));
            cfg.Poner("brillo", (int)Math.Round(Q<Slider>("Brillo").Value));
            cfg.Poner("jugador", luces.Jugador);
            cfg.Poner("brillojugador", luces.BrilloJugador);
            cfg.Poner("micro", luces.Micro);
            cfg.Poner("fijar", Q<CheckBox>("Fijar").IsChecked == true ? 1 : 0);
            cfg.Poner("bandeja", Q<CheckBox>("Bandeja").IsChecked == true ? 1 : 0);
            cfg.Poner("avisar", Q<CheckBox>("Avisar").IsChecked == true ? 1 : 0);
            cfg.Poner("ahorro", Q<CheckBox>("Ahorro").IsChecked == true ? 1 : 0);
            cfg.Poner("silencio", Q<CheckBox>("Silencio").IsChecked == true ? 1 : 0);
            nuc.AplicarOpciones();
            try { cfg.Guardar(); }
            catch (Exception e) { Q<TextBlock>("AvisoSteam").Text = "No se pudieron guardar los ajustes: " + e.Message; }
        }

        void AvisarSteam()
        {
            Q<TextBlock>("AvisoSteam").Text = Sistema.SteamAbierto()
                ? "Steam está abierto y puede poner su propio color. Si pasa, activa «Mantener mi color» o cámbialo en Steam > Parámetros > Mando." : "";
        }

        // ---------- latencia ----------

        void RefrescarLatencia()
        {
            TextBlock media = Q<TextBlock>("LatMedia"), hz = Q<TextBlock>("LatHz"), max = Q<TextBlock>("LatMax"), v = Q<TextBlock>("LatVeredicto");
            Medida m = mando == null ? new Medida() : mando.Medir();
            if (m.Muestras < 100)
            {
                media.Text = hz.Text = max.Text = "–";
                v.Text = mando == null ? "Conecta el mando para medirlo." : "Midiendo…";
                v.Foreground = Tenue;
                return;
            }
            media.Text = m.MediaMs.ToString("0.0") + " ms";
            hz.Text = m.Hz.ToString("0");
            max.Text = m.MaxMs.ToString("0.0") + " ms";
            bool bien = m.MediaMs <= 5 && m.P99Ms <= 12;
            v.Foreground = bien ? Bien : Ambar;
            if (bien) v.Text = mando.Bluetooth ? "Va fluido por Bluetooth." : "Va fluido. Por cable, el mando envía como máximo unos 250 datos por segundo; es su límite de fábrica.";
            else v.Text = mando.Bluetooth ? "Hay tirones por Bluetooth. Acerca el mando al PC, desconecta otros aparatos Bluetooth o usa el cable."
                                          : "Hay tirones por cable. Prueba otro cable u otro puerto USB, directo al PC y sin hub.";
        }

        void ListaLatencia()
        {
            StackPanel l = Q<StackPanel>("LatLista");
            l.Children.Clear();
            bool usb = Sistema.SuspensionUsbActiva();
            Linea(l, !usb, "Suspensión de los puertos USB", usb ? "Activada: Windows puede dormir el puerto" : "Desactivada");
            bool man = Sistema.AhorroQuitado(true), bt = Sistema.AhorroQuitado(false);
            Linea(l, man, "Ahorro de energía del mando", man ? "Desactivado" : "Sin ajustar");
            Linea(l, bt || Sistema.SePuedeDeshacer(), "Ahorro de energía del Bluetooth", bt ? "Desactivado" : (Sistema.SePuedeDeshacer() ? "Tu adaptador no ofrece este ajuste" : "Sin ajustar (solo importa si juegas sin cable)"));
            Q<Button>("BtnDeshacer").IsEnabled = Sistema.SePuedeDeshacer();
        }

        void Linea(Panel p, bool bien, string titulo, string detalle)
        {
            DockPanel d = new DockPanel();
            d.Margin = new Thickness(0, 0, 0, 12);
            // Estrella llena si está bien; hueca y ámbar si hay que mirarlo
            System.Windows.Shapes.Path e = new System.Windows.Shapes.Path();
            e.Data = Ornamentos.FormaEstrella(new Point(11, 11), 10, 0.24);
            e.Fill = bien ? Bien : Brushes.Transparent; e.Stroke = bien ? null : Ambar;
            e.Width = 22; e.Height = 22; e.Margin = new Thickness(0, 0, 12, 0); e.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(e, Dock.Left);
            d.Children.Add(e);
            StackPanel s = new StackPanel();
            TextBlock t = new TextBlock(), x = new TextBlock();
            t.Text = titulo;
            x.Text = detalle; x.Foreground = Tenue; x.FontSize = 13;
            t.TextWrapping = x.TextWrapping = TextWrapping.Wrap;
            s.Children.Add(t); s.Children.Add(x);
            d.Children.Add(s);
            p.Children.Add(d);
        }

        void Elevar(string que, string donde, string exito, bool soltar)
        {
            TextBlock t = Q<TextBlock>(donde);
            t.Foreground = Tenue; t.Text = "Trabajando…";
            string[] botones = { "BtnAhorro", "BtnDeshacer", "BtnReparar", "BtnComprobar" };
            foreach (string b in botones) Q<Button>(b).IsEnabled = false;
            if (soltar) { nuc.Pausado = true; nuc.Soltar(); }
            ThreadPool.QueueUserWorkItem(delegate
            {
                string res = exito;
                bool ok = false;
                try
                {
                    ProcessStartInfo p = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--admin " + que);
                    p.Verb = "runas"; p.UseShellExecute = true;
                    using (Process x = Process.Start(p)) { x.WaitForExit(); ok = x.ExitCode == 0; }
                    if (!ok) res = "No se pudo completar.";
                }
                catch (Win32Exception e) { res = e.NativeErrorCode == 1223 ? "Cancelado: no se cambió nada." : e.Message; }
                w.Dispatcher.BeginInvoke(new Action(delegate
                {
                    nuc.Pausado = false;
                    foreach (string b in botones) Q<Button>(b).IsEnabled = true;
                    t.Text = res; t.Foreground = ok ? Bien : Ambar;
                    MostrarConexion();
                    ListaLatencia();
                    nuc.Buscar();
                    if (soltar) Diagnosticar();
                }));
            });
        }

        // ---------- drivers ----------

        void Diagnosticar()
        {
            TextBlock r = Q<TextBlock>("DrvResumen");
            r.Text = "Comprobando…"; r.Foreground = Tenue;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Diagnostico d = null;
                string error = null;
                try { d = Sistema.Diagnosticar(); } catch (Exception e) { error = e.Message; }
                w.Dispatcher.BeginInvoke(new Action(delegate { MostrarDiagnostico(d, error); }));
            });
        }

        void MostrarDiagnostico(Diagnostico d, string error)
        {
            TextBlock r = Q<TextBlock>("DrvResumen");
            StackPanel l = Q<StackPanel>("DrvLista");
            l.Children.Clear();
            r.Foreground = Ambar;
            if (error != null) { r.Text = "No se pudo comprobar: " + error; return; }
            if (d.Lista.Count == 0) { r.Text = "Windows no ve el mando. Conéctalo; si está enchufado, prueba otro cable: algunos solo cargan."; return; }
            int mal = 0;
            foreach (Dispositivo x in d.Lista)
            {
                if (!x.Bien) mal++;
                Linea(l, x.Bien, x.Nombre, (x.Problema ?? "Correcto") + (x.Driver == null ? "" : ", driver de " + x.Driver));
            }
            foreach (string a in d.Avisos) Linea(l, false, "Aviso", a);
            if (mando != null && mando.VersionFirmware > 0)
                Linea(l, true, "Firmware del mando", string.Format("{0:X}.{1:X2}, del {2}", mando.VersionFirmware >> 8, mando.VersionFirmware & 0xFF, mando.FechaFirmware));
            if (mal > 0) r.Text = mal == 1 ? "Hay un problema con los drivers. Prueba a reinstalarlos." : "Hay " + mal + " problemas con los drivers. Prueba a reinstalarlos.";
            else { r.Text = "Los drivers están bien."; r.Foreground = Bien; }
        }

        // ---------- prueba ----------

        readonly Dictionary<string, Border> fichas = new Dictionary<string, Border>();
        readonly HashSet<string> probados = new HashSet<string>();
        readonly Polyline[] rastro = { new Polyline(), new Polyline() };
        readonly System.Windows.Shapes.Path[] punto = { new System.Windows.Shapes.Path(), new System.Windows.Shapes.Path() };
        Entrada vista;

        void CrearPrueba()
        {
            for (int i = 0; i < 2; i++)
            {
                Canvas c = Q<Canvas>(i == 0 ? "DialL" : "DialR");
                System.Windows.Shapes.Path fondo = new System.Windows.Shapes.Path();
                fondo.Data = Geometry.Parse("M 6,70 A 64,64 0 1 1 134,70 A 64,64 0 1 1 6,70 M 2,70 L 138,70 M 70,2 L 70,138");
                fondo.Stroke = Contorno;
                System.Windows.Shapes.Path zona = new System.Windows.Shapes.Path(); // el 8 % que se considera reposo
                zona.Data = new EllipseGeometry(new Point(70, 70), 64 * 0.08, 64 * 0.08); zona.Stroke = Tenue;
                rastro[i].Stroke = Tenue; rastro[i].StrokeThickness = 1;
                punto[i].Data = Ornamentos.FormaEstrella(new Point(0, 0), 13, 0.3);
                punto[i].SetResourceReference(Shape.FillProperty, "Acento");
                foreach (UIElement u in new UIElement[] { fondo, zona, rastro[i], punto[i] }) c.Children.Add(u);
            }
            foreach (Boton b in Boton.Todos)
            {
                TextBlock t = new TextBlock();
                t.Text = b.Rotulo; t.TextAlignment = TextAlignment.Center;
                if (b.Rotulo.Length == 1) t.FontFamily = new FontFamily("Segoe UI Symbol");
                Border f = new Border();
                f.BorderThickness = new Thickness(1); f.Margin = new Thickness(0, 0, 6, 6); f.Height = 28; f.MinWidth = 36; f.Padding = new Thickness(8, 0, 8, 0);
                t.VerticalAlignment = VerticalAlignment.Center;
                f.Child = t;
                fichas[b.Nombre] = f;
                Q<WrapPanel>("Lista").Children.Add(f);
            }
            Q<Button>("BtnRepetir").Click += delegate { probados.Clear(); vista = null; foreach (Polyline p in rastro) p.Points.Clear(); };
        }

        void RefrescarPrueba()
        {
            Mando m = mando;
            Entrada e = m == null ? new Entrada() : m.Ultima;
            double[] q = m == null ? new double[] { 1, 0, 0, 0 } : m.Postura.Actual;
            if (e == vista) return;
            bool nueva = vista == null;
            vista = e;
            Dial(0, e.LX, e.LY); Dial(1, e.RX, e.RY);
            Nivel("L2", e.L2); Nivel("R2", e.R2);
            double delante, derecha;
            Postura.Grados(q, out delante, out derecha);
            Q<TextBlock>("Sticks").Text = m == null ? "Conecta el mando para probarlo."
                : string.Format("Izquierdo {0:0} %, {1:0} %     Derecho {2:0} %, {3:0} %     Inclinación {4:0}°, {5:0}°\nSi un stick suelto se sale del círculo pequeño, se desvía solo.",
                    DibujoMando.Eje(e.LX) * 100, DibujoMando.Eje(e.LY) * 100, DibujoMando.Eje(e.RX) * 100, DibujoMando.Eje(e.RY) * 100, delante, derecha);
            foreach (Boton b in Boton.Todos)
            {
                bool si = b.Pulsado(e);
                Border f = fichas[b.Nombre];
                if (si) nueva |= probados.Add(b.Nombre);
                string estado = si ? "si" : probados.Contains(b.Nombre) ? "ya" : "no";
                if (!nueva && (string)f.Tag == estado) continue;
                f.Tag = estado;
                TextBlock t = (TextBlock)f.Child;
                if (si) f.SetResourceReference(Border.BackgroundProperty, "Acento"); else f.Background = estado == "ya" ? Bien : Brushes.Transparent;
                f.BorderBrush = estado == "no" ? Contorno : Bien;
                Color a = ((SolidColorBrush)w.Resources["Acento"]).Color;
                t.Foreground = estado == "no" ? Tenue : si && a.R * 0.3 + a.G * 0.59 + a.B * 0.11 < 110 ? Brushes.White : Brushes.Black;
            }
            Q<TextBlock>("Cuenta").Text = probados.Count == Boton.Todos.Length ? "Todos funcionan" : probados.Count + " de " + Boton.Todos.Length + " probados";
        }

        void Dial(int i, byte bx, byte by)
        {
            Point p = new Point(70 + DibujoMando.Eje(bx) * 64, 70 + DibujoMando.Eje(by) * 64);
            punto[i].RenderTransform = new TranslateTransform(p.X, p.Y);
            PointCollection r = rastro[i].Points;
            if (r.Count > 0 && (r[r.Count - 1] - p).Length < 1.5) { if (r.Count > 1) r.RemoveAt(0); return; } // el rastro se borra solo
            r.Add(p);
            if (r.Count > 45) r.RemoveAt(0);
        }

        void Nivel(string n, byte v)
        {
            Q<Rectangle>("Bar" + n).Height = 110 * v / 255.0;
            Q<TextBlock>("Txt" + n).Text = v == 0 ? n : (v * 100 / 255) + " %";
        }

        void Vibrar(byte fuerte, byte suave)
        {
            Mando m = mando;
            if (m == null) return;
            m.Vibrar(fuerte, suave);
            DispatcherTimer t = null;
            t = Nucleo.Reloj(500, delegate { t.Stop(); m.Vibrar(0, 0); });
            t.Start();
        }

        // ---------- ventana ----------

        bool Visible(string pag) { return w.IsVisible && Q<FrameworkElement>(pag).Visibility == Visibility.Visible; }

        void VerPagina(string p)
        {
            foreach (string n in new string[] { "Luces", "Latencia", "Drivers", "Prueba", "Opciones" })
                Q<FrameworkElement>("Pag" + n).Visibility = n == p ? Visibility.Visible : Visibility.Collapsed;
            if (p == "Latencia") ListaLatencia();
            if (p == "Drivers") Diagnosticar();
        }

        void Refrescar(object s, EventArgs a)
        {
            if (Visible("PagPrueba")) RefrescarPrueba();
            dibujo.Mover(mando == null ? new Entrada() : mando.Ultima);
            if (Visible("PagLatencia") && Environment.TickCount / 250 != ultimoCuarto) { ultimoCuarto = Environment.TickCount / 250; RefrescarLatencia(); }
        }
        int ultimoCuarto;

        void Cerrada(object s, EventArgs e)
        {
            nuc.Cambio -= AlCambiar;
            if (guardar.IsEnabled) { guardar.Stop(); Guardar(); }
            lento.Stop(); rapido.Stop();
            if (mando != null) mando.LeerEntrada(false);
            nuc.VentanaCerrada();
        }
    }
}
