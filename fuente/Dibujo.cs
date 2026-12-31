// El mando dibujado en la ventana: enseña las luces reales y los botones que se pulsan.
// Está calcado del molde que eligió el usuario; las medidas son las de esa imagen (750 x 750, simétrica en x = 375).
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DualSenseApp
{
    class DibujoMando
    {
        const double Eje0 = 375, DX = -55, DY = -170; // del molde al lienzo de 640 x 430
        static readonly Brush Tinta = P("#C9CDDB"), Fondo = P("#19191B"), Mango = P("#242429"), Tecla = P("#2E2F36"), Goma = P("#34353D"),
            LedApagado = P("#4A4C57"), Naranja = P("#FF9A3D"), Blanco = P("#FFFFFF");
        static readonly int[][] Leds = { new int[0], new[] { 2 }, new[] { 1, 3 }, new[] { 0, 2, 4 }, new[] { 0, 1, 3, 4 }, new[] { 0, 1, 2, 3, 4 } };

        readonly Canvas lienzo;
        readonly Dictionary<string, Shape> piezas = new Dictionary<string, Shape>();
        readonly Dictionary<string, Brush> reposo = new Dictionary<string, Brush>();
        readonly List<Path> barra = new List<Path>();
        readonly Ellipse[] leds = new Ellipse[5], dedos = new Ellipse[2];
        readonly TranslateTransform movIzq = new TranslateTransform(), movDer = new TranslateTransform();
        readonly Path penumbra;
        Brush acento = Blanco;

        static Brush P(string s) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }
        public static double Eje(byte v) { return Math.Max(-1, (v - 128) / 127.0); }

        /// <summary>Un trazo del molde llevado al lienzo, o su reflejo para la otra mitad.</summary>
        static Geometry Calco(string trazo, bool espejo = false)
        {
            Geometry g = Geometry.Parse(trazo).Clone();
            g.Transform = espejo ? new MatrixTransform(-1, 0, 0, 1, 2 * Eje0 + DX, DY) : new MatrixTransform(1, 0, 0, 1, DX, DY);
            g.Freeze();
            return g;
        }
        static Geometry Union(params Geometry[] l)
        {
            Geometry r = l[0];
            for (int i = 1; i < l.Length; i++) r = Geometry.Combine(r, l[i], GeometryCombineMode.Union, null);
            return r;
        }

        Path Traza(Geometry g, Brush relleno, Brush borde, double grosor)
        {
            Path p = new Path();
            p.Data = g; p.Fill = relleno; p.Stroke = borde; p.StrokeThickness = grosor;
            p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round; p.StrokeLineJoin = PenLineJoin.Round;
            lienzo.Children.Add(p);
            return p;
        }
        void Pieza(string n, Geometry g, Brush relleno, double grosor = Fino) { piezas[n] = Traza(g, relleno, Tinta, grosor); reposo[n] = relleno; }
        static Geometry Circulo(double x, double y, double r) { return new EllipseGeometry(new Point(x + DX, y + DY), r, r); }
        static Geometry Pastilla(double x, double y, double an, double al, double giro)
        {
            RectangleGeometry g = new RectangleGeometry(new Rect(x + DX - an / 2, y + DY - al / 2, an, al), Math.Min(an, al) / 2, Math.Min(an, al) / 2);
            g.Transform = new RotateTransform(giro, x + DX, y + DY);
            return g;
        }
        Ellipse Punto(double x, double y, double r, Brush b)
        {
            Ellipse e = new Ellipse();
            e.Width = e.Height = r * 2; e.Fill = b;
            Canvas.SetLeft(e, x + DX - r); Canvas.SetTop(e, y + DY - r);
            lienzo.Children.Add(e);
            return e;
        }

        const double Grueso = 3.4, Fino = 2.6;

        public DibujoMando(Canvas c)
        {
            lienzo = c;
            // Mitades izquierdas del molde: silueta, empuñadura, L1 y panel táctil
            const string silueta = "M 376,198 C 330,198 288,200.5 245,208 L 239,207 C 213,209 188,213 165,218.8 C 158,220 155.5,221.5 153,227 C 120,291 97,372 97,455 C 97,500 106,533 119,546 C 128,555 150,562 171,562 C 178,562 180,558.5 183.5,551 C 195.5,526 206.5,498 214.8,471 C 223,444.5 236,431 263,431.5 C 300,433.5 335,435 376,435 Z",
                mango = "M 158,220.5 C 185,213.5 212,209 238,207.2 C 249,207 256,212 258.5,223 L 270.5,283 C 273,300 273,309 266,318.5 C 240,349 212,391 187,448 C 172,484 164,517 155,540 C 151,551 146,557 138,557 C 128,554 122,549 119,546 C 106,533 97,500 97,455 C 97,372 120,291 153,227 C 154.5,223.5 155.5,222 158,221.5 Z",
                l1 = "M 165,219.5 L 167,211.5 C 167.5,209 169,208 171,207 C 187,197.5 201,194 218,194 C 226,194 230,194.5 235,196 C 237,196.5 237.5,197.5 238,199.5 L 239.5,207.5 C 213,209 188,213 165,218.8 Z",
                l2 = "M 172,206 L 175,192 C 176,188 178,186 181,184.5 C 194,178.5 207,176.5 221,177 C 228,177.3 231,179 232,183 L 235,196 L 218,200 Z",
                panel = "M 376,198 C 342,198 308,200 276,204 C 268,205 263.5,208.5 264.5,216 C 267,238 272,262 276,281 C 281,308 290,318 313,318 L 376,318 Z",
                luz = "M 262,214 C 264.5,238 270,262 273.5,283 C 279,311 291,322.3 313,322.3";

            Geometry cuerpo = Union(Calco(silueta), Calco(silueta, true)), gatillos = Union(Calco(l1), Calco(l1, true), Calco(l2), Calco(l2, true));
            Traza(Union(cuerpo, gatillos), Fondo, Fondo, 12); // reborde oscuro, para que se recorte sobre las manos
            Pieza("L2", Calco(l2), Tecla); Pieza("R2", Calco(l2, true), Tecla);
            Pieza("L1", Calco(l1), Tecla); Pieza("R1", Calco(l1, true), Tecla);
            Traza(cuerpo, Fondo, null, 0);

            // Barra de luz en el canal que rodea el panel: tres trazos superpuestos hacen el resplandor
            foreach (double grosor in new double[] { 26, 14, 5 })
                foreach (bool espejo in new bool[] { false, true })
                {
                    Path p = Traza(Calco(luz, espejo), null, Blanco, grosor);
                    p.Opacity = grosor > 20 ? 0.16 : grosor > 10 ? 0.32 : 1;
                    p.Clip = cuerpo;
                    barra.Add(p);
                }
            foreach (bool espejo in new bool[] { false, true }) Traza(Calco(mango, espejo), Mango, Tinta, Fino);
            // Borde exterior del canal, por debajo del panel
            Traza(Calco("M 270.5,283 C 276,315 288,326.5 312,326.5 L 438,326.5 C 462,326.5 474,315 479.5,283"), null, Tinta, Fino);
            Pieza("Tactil", Union(Calco(panel), Calco(panel, true)), Tecla);
            Traza(cuerpo, null, Tinta, Grueso);

            // Cruceta
            string[] n = { "Arriba", "Der", "Abajo", "Izq" };
            for (int i = 0; i < 4; i++)
            {
                Geometry f = Geometry.Parse("M -9.5,-46 L 9.5,-46 C 13.5,-46 16,-43.5 15.7,-39.5 L 14,-23 C 13.8,-20.5 13,-19.5 11.5,-18 L 2.5,-8.5 C 1,-7 -1,-7 -2.5,-8.5 L -11.5,-18 C -13,-19.5 -13.8,-20.5 -14,-23 L -15.7,-39.5 C -16,-43.5 -13.5,-46 -9.5,-46 Z").Clone();
                TransformGroup t = new TransformGroup();
                t.Children.Add(new RotateTransform(90 * i)); t.Children.Add(new TranslateTransform(201.5 + DX, 300 + DY));
                f.Transform = t;
                Pieza(n[i], f, Tecla);
            }

            // Botones de acción
            Pieza("Triangulo", Circulo(548, 259, 18.5), Tecla); Pieza("Circulo", Circulo(589, 300, 18.5), Tecla);
            Pieza("Equis", Circulo(548, 341, 18.5), Tecla); Pieza("Cuadrado", Circulo(507, 300, 18.5), Tecla);
            Traza(Calco("M 548,250 L 556.5,265 L 539.5,265 Z"), null, Tinta, 2);
            Traza(Circulo(589, 300, 8), null, Tinta, 2);
            Traza(Calco("M 541,334 L 555,348 M 555,334 L 541,348"), null, Tinta, 2);
            Traza(Calco("M 500,293 L 514,293 L 514,307 L 500,307 Z"), null, Tinta, 2);
            Pieza("Create", Pastilla(245, 239, 12.5, 26, -11), Tecla); Pieza("Options", Pastilla(505, 239, 12.5, 26, 11), Tecla);

            Stick("L3", 286, movIzq); Stick("R3", 464, movDer);

            // Centro: luces de jugador en el canal, altavoz, PS, micrófono
            for (int i = 0; i < 5; i++) leds[i] = Punto(Eje0 + (i - 2) * 12, 322.3, 2.6, LedApagado);
            GeometryGroup altavoz = new GeometryGroup();
            for (int i = 0; i < 5; i++) altavoz.Children.Add(Circulo(354 + i * 10.4, 335.5, 3));
            for (int i = 0; i < 4; i++) altavoz.Children.Add(Circulo(359.5 + i * 10.3, 344, 3));
            Traza(altavoz, null, Tinta, 1.7);
            Pieza("PS", Circulo(Eje0, 371.5, 19), Brushes.Transparent, 0); // el logotipo se ilumina entero al pulsarlo
            Traza(Calco("M 370.5,357.5 L 370.5,383 L 376.3,385 L 376.3,363.5 C 376.3,361.5 378.3,361.8 378.3,364 L 378.3,371 C 382.5,373 385,370.5 385,366.5 C 385,361.5 382,359.8 377,358.8 Z"), null, Tinta, 1.9);
            Traza(Calco("M 370.5,373.5 L 361,376.8 C 356.5,378.3 356.5,380.5 360,381.5 C 364,382.6 367,382 370.5,380.8 M 370.5,377.2 L 366,378.8 M 378.3,375.8 C 382,374.3 386,374.3 389.5,375.5 C 393.5,376.8 393,379 389.5,380.2 L 378.3,384.2 M 378.3,380.2 L 385,377.8"), null, Tinta, 1.9);
            Pieza("Mute", Pastilla(Eje0, 406, 27, 6, 0), Fondo, 2.2);
            Traza(Calco("M 370.5,429.5 L 379.5,429.5 L 379.5,431.5 L 370.5,431.5 Z"), null, Tinta, 1.6);

            for (int i = 0; i < 2; i++)
            {
                dedos[i] = Punto(0, 0, 9, Blanco);
                dedos[i].Stroke = Fondo; dedos[i].StrokeThickness = 2; dedos[i].Visibility = Visibility.Hidden;
            }

            // Sin mando, una sombra lo deja apagado sin transparentar lo de detrás
            penumbra = Traza(Union(cuerpo, gatillos), P("#A819191B"), P("#A819191B"), Grueso);
        }

        void Stick(string n, double x, TranslateTransform mov)
        {
            Traza(Circulo(x, 375.5, 36.5), Fondo, Tinta, 1.8);
            Pieza(n, Circulo(x, 375.5, 32.8), Goma);
            piezas[n].RenderTransform = mov;
            Traza(Circulo(x, 375.5, 20.5), null, Tinta, Fino).RenderTransform = mov;
        }

        /// <summary>Pone las luces como están en el mando.</summary>
        public void Encender(Luces l, bool conectado, Brush resalte)
        {
            acento = resalte;
            foreach (Ellipse d in dedos) d.Fill = resalte;
            penumbra.Visibility = conectado ? Visibility.Hidden : Visibility.Visible;
            bool hay = conectado && l.R + l.G + l.B > 0;
            // En pantalla el color va algo más claro que el dato, como se ve un LED de verdad.
            Color c = Color.FromRgb(l.R, l.G, l.B);
            foreach (Path p in barra)
            {
                bool fino = p.StrokeThickness < 10;
                p.Visibility = hay || fino ? Visibility.Visible : Visibility.Hidden;
                p.Stroke = hay ? new SolidColorBrush(c) : LedApagado;
            }
            for (int i = 0; i < 5; i++) leds[i].Fill = conectado && Array.IndexOf(Leds[l.Jugador], i) >= 0 ? Blanco : LedApagado;
            reposo["Mute"] = conectado && l.Micro > 0 ? Naranja : Fondo;
        }

        void Boton(string n, bool si) { piezas[n].Fill = si ? acento : reposo[n]; }

        static double Suave(byte v) { double e = Eje(v); return Math.Abs(e) < 0.04 ? 0 : e * 13; } // sin temblor en reposo

        public void Mover(Entrada e)
        {
            foreach (Boton b in DualSenseApp.Boton.Todos) if (b.Nombre != "L2" && b.Nombre != "R2") Boton(b.Nombre, b.Pulsado(e));
            Gatillo("L2", e.L2); Gatillo("R2", e.R2);
            movIzq.X = Suave(e.LX); movIzq.Y = Suave(e.LY); movDer.X = Suave(e.RX); movDer.Y = Suave(e.RY);
            Dedo(0, e.T1X, e.T1Y, e.B2); Dedo(1, e.T2X, e.T2Y, e.B2);
        }

        /// <summary>Un punto donde se apoya cada dedo en el panel (1920 x 1080).</summary>
        void Dedo(int i, int x, int y, byte b2)
        {
            Ellipse d = dedos[i];
            Visibility v = x < 0 ? Visibility.Hidden : Visibility.Visible;
            if (d.Visibility != v) d.Visibility = v;
            if (x < 0) return;
            double fy = Math.Min(1, y / 1079.0), borde = 277 + fy * 14; // el panel se estrecha hacia abajo
            Canvas.SetLeft(d, borde + Math.Min(1, x / 1919.0) * 2 * (Eje0 - borde) + DX - 9); Canvas.SetTop(d, 213 + fy * 93 + DY - 9);
        }

        void Gatillo(string n, byte v)
        {
            Shape s = piezas[n];
            SolidColorBrush a = acento as SolidColorBrush;
            if (v < 4 || a == null) { s.Fill = reposo[n]; return; }
            Color b = ((SolidColorBrush)reposo[n]).Color;
            double f = v / 255.0;
            Color c = Color.FromRgb((byte)(b.R + (a.Color.R - b.R) * f), (byte)(b.G + (a.Color.G - b.G) * f), (byte)(b.B + (a.Color.B - b.B) * f));
            SolidColorBrush ya = s.Fill as SolidColorBrush;
            if (ya == null || ya.Color != c) s.Fill = new SolidColorBrush(c);
        }
    }
}
