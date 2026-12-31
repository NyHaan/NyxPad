// Decisiones sobre batería y quietud. Sin hardware ni reloj propio, para poder probarlas aparte.
using System;

namespace DualSenseApp
{
    /// <summary>Decide si el mando lleva quieto el tiempo pedido. Sin hardware ni reloj propio, para poder probarlo.</summary>
    public class DetectorQuieto
    {
        // En la mano siempre hay más movimiento que esto; en la mesa, el ruido del sensor es menor. 8192 = 1 g.
        const int Movimiento = 300, Stick = 10;
        Entrada antes;
        double desde, ultima;

        public void Reiniciar() { antes = null; }

        public bool Muestra(Entrada e, double seg, int minutos)
        {
            // Un hueco largo entre muestras significa que el PC estuvo suspendido: se empieza de cero.
            if (antes == null || seg - ultima > 90 || Usado(antes, e)) desde = seg;
            antes = e; ultima = seg;
            return minutos > 0 && seg - desde >= minutos * 60;
        }

        static bool Usado(Entrada a, Entrada b)
        {
            if ((b.B0 & 15) != 8 || (b.B0 & 0xF0) != 0 || b.B1 != 0 || (b.B2 & 7) != 0) return true;
            if (Math.Abs(a.LX - b.LX) > Stick || Math.Abs(a.LY - b.LY) > Stick || Math.Abs(a.RX - b.RX) > Stick || Math.Abs(a.RY - b.RY) > Stick) return true;
            return Math.Abs(a.AX - b.AX) > Movimiento || Math.Abs(a.AY - b.AY) > Movimiento || Math.Abs(a.AZ - b.AZ) > Movimiento;
        }
    }

    /// <summary>Decide cuándo toca avisar: al bajar al 15 % y después cada 5 minutos hasta que se cargue.</summary>
    public class AvisoBateria
    {
        public const int Limite = 15;
        const double Repetir = 300;
        double ultimo = double.NegativeInfinity;

        public void Reiniciar() { ultimo = double.NegativeInfinity; }

        public bool Muestra(Entrada e, double seg)
        {
            if (e.Bateria < 0) return false;
            if (e.Carga != 0 || e.Bateria > Limite) { Reiniciar(); return false; }
            if (seg - ultimo < Repetir) return false;
            ultimo = seg;
            return true;
        }
    }

    /// <summary>Luces suaves por debajo del 30 %. Vuelve a lo normal al cargar o desde el 45 %, para no oscilar.</summary>
    public class AhorroLuces
    {
        public bool Activo { get; private set; }
        public void Reiniciar() { Activo = false; }
        public void Muestra(Entrada e)
        {
            if (e.Bateria < 0) return;
            if (e.Carga != 0 || e.Bateria >= 45) Activo = false;
            else if (e.Bateria < 30) Activo = true;
        }
    }

    /// <summary>
    /// Calcula cuánto queda midiendo lo que tarda en gastarse cada 10 %. Solo aprende de tramos vistos
    /// enteros, así que la primera vez necesita uno completo; lo aprendido se guarda para otros días.
    /// </summary>
    public class EstimadorBateria
    {
        public int MinPorTramo;     // 0 = aún no se sabe
        public int Tramo = -1;      // 0..10, decenas de batería
        public double Segundos;     // uso en el tramo actual
        public bool Entero;         // se vio empezar el tramo actual
        double ultima = double.NaN;

        public void Pausa() { ultima = double.NaN; }

        /// <returns>true si ha cambiado algo que conviene guardar.</returns>
        public bool Muestra(Entrada e, double seg)
        {
            if (e.Bateria < 0) return false;
            double paso = seg - ultima;
            bool seguido = paso >= 0 && paso <= 90; // falso también si no hay muestra anterior
            ultima = seg;
            if (e.Carga != 0)
            {
                bool habia = Tramo >= 0;
                Tramo = -1; Segundos = 0; Entero = false;
                return habia;
            }
            int k = e.Bateria >= 100 ? 10 : e.Bateria / 10;
            if (seguido && Tramo >= 0) Segundos += paso;
            if (k == Tramo) return false;
            bool bajaUno = seguido && k == Tramo - 1;
            if (bajaUno && Entero)
            {
                int m = (int)Math.Round(Segundos / 60);
                if (m >= 10 && m <= 240) MinPorTramo = MinPorTramo == 0 ? m : (int)Math.Round(MinPorTramo * 0.6 + m * 0.4);
            }
            Tramo = k; Segundos = 0; Entero = bajaUno;
            return true;
        }

        /// <summary>Minutos que quedan, o -1 si aún no se sabe.</summary>
        public int Quedan()
        {
            if (MinPorTramo <= 0 || Tramo < 0) return -1;
            double resto = Entero ? Math.Max(MinPorTramo * 0.1, MinPorTramo - Segundos / 60) : MinPorTramo / 2.0;
            return (int)Math.Round(Tramo * MinPorTramo + resto);
        }

        public string Texto()
        {
            int m = Quedan();
            if (m < 0) return "";
            if (m < 15) return "queda muy poco";
            if (m < 55) return "quedan unos " + (int)Math.Round(m / 10.0) * 10 + " min";
            int h = (int)Math.Round(m / 60.0);
            return h == 1 ? "queda alrededor de 1 hora" : "quedan unas " + h + " horas";
        }
    }
}
