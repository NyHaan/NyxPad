// Lo que se comprueba en la página Prueba: la inclinación del mando y cada botón.
using System;

namespace DualSenseApp
{
    /// <summary>Calcula cómo está inclinado el mando con el giroscopio y la gravedad. X derecha, Y hacia arriba, Z hacia el jugador.</summary>
    public class Postura
    {
        const double Rad = Math.PI / 180 / 16.384;
        double w = 1, x, y, z, bx, by, bz, quieto, calmado;
        uint antes;
        bool hay;
        volatile double[] actual = { 1, 0, 0, 0 };
        public double[] Actual { get { return actual; } } // w, x, y, z

        public void Paso(Entrada e)
        {
            double dt = hay ? unchecked(e.Reloj - antes) / 3e6 : 0;
            double a = Math.Sqrt((double)e.AX * e.AX + (double)e.AY * e.AY + (double)e.AZ * e.AZ);
            antes = e.Reloj;
            bool primera = !hay || dt > 0.5;
            hay = true;
            if (a < 1) return;
            double ax = e.AX / a, ay = e.AY / a, az = e.AZ / a;
            if (primera) { Enderezar(ax, ay, az); Publicar(); return; }
            if (dt <= 0) return;

            // Quieto: se aprende el error del giroscopio y el dibujo vuelve despacio a mirar al frente
            double agitado = Math.Abs(e.GX - bx) + Math.Abs(e.GY - by) + Math.Abs(e.GZ - bz);
            bool llano = Math.Abs(a - 8192) < 800;
            quieto = agitado < 60 && llano ? quieto + dt : 0;
            calmado = agitado < 330 && llano ? calmado + dt : 0; // en las manos siempre queda algo de pulso: hasta 20 grados por segundo
            if (quieto > 0.4)
            {
                double k = Math.Min(1, dt * 2);
                bx += (e.GX - bx) * k; by += (e.GY - by) * k; bz += (e.GZ - bz) * k;
            }

            // Hacia dónde cree que está el cielo, visto desde el mando
            double cx = 2 * (x * y + w * z), cy = 1 - 2 * (x * x + z * z), cz = 2 * (y * z - w * x);
            double kp = Math.Abs(a - 8192) < 2000 ? 2 : 0; // con sacudidas la gravedad no es de fiar
            double gx = (e.GX - bx) * Rad + kp * (ay * cz - az * cy), gy = (e.GY - by) * Rad + kp * (az * cx - ax * cz), gz = (e.GZ - bz) * Rad + kp * (ax * cy - ay * cx);
            double h = dt / 2, nw = w - h * (x * gx + y * gy + z * gz), nx = x + h * (w * gx + y * gz - z * gy), ny = y + h * (w * gy + z * gx - x * gz), nz = z + h * (w * gz + x * gy - y * gx);
            w = nw; x = nx; y = ny; z = nz;
            if (calmado > 0.6)
            {
                double fx = 1 - 2 * (y * y + z * z), fz = 2 * (x * z - w * y);
                if (fx * fx + fz * fz > 0.1)
                {
                    double g = Math.Atan2(fz, fx) * Math.Min(1, dt * (quieto > 0.6 ? 2.5 : 1.5)) / 2, c = Math.Cos(g), s = Math.Sin(g); // giro sobre la vertical
                    nw = c * w - s * y; nx = c * x + s * z; ny = c * y + s * w; nz = c * z - s * x;
                    w = nw; x = nx; y = ny; z = nz;
                }
            }
            Publicar();
        }

        /// <summary>Postura mirando al frente que deja la gravedad donde se ha medido.</summary>
        void Enderezar(double ax, double ay, double az)
        {
            // Giro más corto que lleva la vertical medida al eje Y
            if (ay < -0.999) { w = 0; x = 0; y = 0; z = 1; return; }
            w = 1 + ay; x = -az; y = 0; z = ax;
        }

        void Publicar()
        {
            double n = Math.Sqrt(w * w + x * x + y * y + z * z);
            w /= n; x /= n; y /= n; z /= n;
            actual = new double[] { w, x, y, z };
        }

        /// <summary>Grados de inclinación: hacia delante (el borde de los gatillos baja) y hacia la derecha.</summary>
        public static void Grados(double[] q, out double delante, out double derecha)
        {
            double w = q[0], x = q[1], y = q[2], z = q[3];
            delante = -Math.Asin(Math.Max(-1, Math.Min(1, 2 * (w * x - y * z)))) * 180 / Math.PI; // cuánto cae el lado de los gatillos
            derecha = -Math.Asin(Math.Max(-1, Math.Min(1, 2 * (x * y + w * z)))) * 180 / Math.PI;
        }
    }

    /// <summary>Todo lo que se puede pulsar, con su nombre en los dibujos y en la lista de comprobación.</summary>
    class Boton
    {
        public string Nombre, Rotulo;
        public Func<Entrada, bool> Pulsado;
        Boton(string n, string r, Func<Entrada, bool> f) { Nombre = n; Rotulo = r; Pulsado = f; }
        static bool Cruz(Entrada e, int a, int b, int c) { int h = e.B0 & 15; return h == a || h == b || h == c; }
        public static readonly Boton[] Todos =
        {
            new Boton("Cuadrado", "□", delegate(Entrada e) { return (e.B0 & 16) != 0; }), new Boton("Equis", "✕", delegate(Entrada e) { return (e.B0 & 32) != 0; }),
            new Boton("Circulo", "○", delegate(Entrada e) { return (e.B0 & 64) != 0; }), new Boton("Triangulo", "△", delegate(Entrada e) { return (e.B0 & 128) != 0; }),
            new Boton("Arriba", "↑", delegate(Entrada e) { return Cruz(e, 7, 0, 1); }), new Boton("Abajo", "↓", delegate(Entrada e) { return Cruz(e, 3, 4, 5); }),
            new Boton("Izq", "←", delegate(Entrada e) { return Cruz(e, 5, 6, 7); }), new Boton("Der", "→", delegate(Entrada e) { return Cruz(e, 1, 2, 3); }),
            new Boton("L1", "L1", delegate(Entrada e) { return (e.B1 & 1) != 0; }), new Boton("R1", "R1", delegate(Entrada e) { return (e.B1 & 2) != 0; }),
            new Boton("L2", "L2", delegate(Entrada e) { return e.L2 > 25; }), new Boton("R2", "R2", delegate(Entrada e) { return e.R2 > 25; }),
            new Boton("L3", "L3", delegate(Entrada e) { return (e.B1 & 64) != 0; }), new Boton("R3", "R3", delegate(Entrada e) { return (e.B1 & 128) != 0; }),
            new Boton("Create", "Create", delegate(Entrada e) { return (e.B1 & 16) != 0; }), new Boton("Options", "Options", delegate(Entrada e) { return (e.B1 & 32) != 0; }),
            new Boton("Tactil", "Panel", delegate(Entrada e) { return (e.B2 & 2) != 0; }), new Boton("PS", "PS", delegate(Entrada e) { return (e.B2 & 1) != 0; }),
            new Boton("Mute", "Micro", delegate(Entrada e) { return (e.B2 & 4) != 0; })
        };
    }
}
