using System;
using System.IO;

namespace ConviTEC;

public enum EstadoPedido { Pendiente, Entregado, Cancelado }

public class SedeConfig
{
    public string CodigoSede { get; init; } = "SJO";
    public string NombreSede { get; init; } = "San José (Sede)";
    public string UbicacionGrafo { get; init; } = "San José (Sede)";
    public int PuertoHttp { get; init; } = 5003;
    public string RabbitHost { get; init; } = "localhost";
    public int RabbitPuerto { get; init; } = 5672;
    public string RutaDatosSede { get; init; } = Path.Combine("data", "sede_SJO");
    public string RutaRutasJson { get; init; } = Path.Combine("data", "rutas.json");

    public static SedeConfig DesdeArgs(string[] args)
    {
        string sede = "SJO", rabbitHost = "localhost", dataDir = "data";
        string? nombre = null, ubicacion = null;
        int? puerto = null;
        int rabbitPuerto = 5672;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i].Trim();
            int eq = arg.IndexOf('=');
            string clave, valor;

            if (eq > 0)
            {
                clave = arg.Substring(0, eq).ToLowerInvariant();
                valor = arg.Substring(eq + 1).Trim();
            }
            else if (arg.StartsWith("--") && i + 1 < args.Length)
            {
                clave = arg.ToLowerInvariant();
                valor = args[++i].Trim();
            }
            else continue;

            if (clave == "--sede") sede = valor.ToUpperInvariant();
            else if (clave == "--puerto") puerto = ParsePuerto(valor, "HTTP");
            else if (clave == "--rabbithost") rabbitHost = valor;
            else if (clave == "--rabbitpuerto") rabbitPuerto = ParsePuerto(valor, "RabbitMQ");
            else if (clave == "--nombresede") nombre = valor;
            else if (clave == "--ubicacion") ubicacion = valor;
            else if (clave == "--datadir") dataDir = valor;
        }

        (string nombreDefecto, int puertoDefecto) = sede switch
        {
            "LIB" => ("Liberia (Sede)", 5001),
            "ALA" => ("Alajuela (Sede)", 5002),
            "SJO" => ("San José (Sede)", 5003),
            "LIM" => ("Limón (Sede)", 5004),
            _ => throw new ArgumentException($"Sede inválida '{sede}'. Use: LIB, ALA, SJO o LIM.")
        };

        string nombreFinal = string.IsNullOrWhiteSpace(nombre) ? nombreDefecto : nombre;
        return new SedeConfig
        {
            CodigoSede = sede,
            NombreSede = nombreFinal,
            UbicacionGrafo = string.IsNullOrWhiteSpace(ubicacion) ? nombreFinal : ubicacion,
            PuertoHttp = puerto ?? puertoDefecto,
            RabbitHost = rabbitHost,
            RabbitPuerto = rabbitPuerto,
            RutaDatosSede = Path.Combine(dataDir, $"sede_{sede}"),
            RutaRutasJson = Path.Combine(dataDir, "rutas.json")
        };
    }

    private static int ParsePuerto(string valor, string tipo) =>
        int.TryParse(valor, out int p) && p is >= 1 and <= 65535
            ? p
            : throw new ArgumentException($"Puerto {tipo} inválido: '{valor}'.");
}

public class Producto
{
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Descripcion { get; set; } = "";
    public string Categoria { get; set; } = "";
    public decimal PrecioUnitario { get; set; }
}

public class ItemInventario : Producto
{
    public int CantidadDisponible { get; set; }
    public int CantidadReservada { get; set; }

    public void Agregar(int cantidad)
    {
        if (cantidad <= 0) throw new ArgumentException("La cantidad a agregar debe ser mayor a cero.");
        CantidadDisponible += cantidad;
    }

    public bool Reservar(int cantidad)
    {
        if (cantidad <= 0 || cantidad > CantidadDisponible) return false;
        CantidadDisponible -= cantidad;
        CantidadReservada += cantidad;
        return true;
    }

    public bool Confirmar(int cantidad)
    {
        if (cantidad <= 0 || cantidad > CantidadReservada) return false;
        CantidadReservada -= cantidad;
        return true;
    }

    public bool Liberar(int cantidad)
    {
        if (cantidad <= 0 || cantidad > CantidadReservada) return false;
        CantidadReservada -= cantidad;
        CantidadDisponible += cantidad;
        return true;
    }
}

public class DetallePedido
{
    public string CodigoProducto { get; set; } = "";
    public string NombreProducto { get; set; } = "";
    public int Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public string SedeProveedora { get; set; } = "";
    public decimal Subtotal => Cantidad * PrecioUnitario;
}

public class Pedido
{
    public string IdPedido { get; set; } = "";
    public DateTime FechaCreacion { get; set; } = DateTime.Now;
    public string SedeOrigen { get; set; } = "";
    public string DestinoEntrega { get; set; } = "";
    public EstadoPedido Estado { get; set; } = EstadoPedido.Pendiente;
    public string MotivoRechazo { get; set; } = "";
    public decimal MontoTotal { get; set; }
    public int TiempoTrasladoMin { get; set; }
    public DetallePedido[] Detalles { get; set; } = Array.Empty<DetallePedido>();

    public void RecalcularTotal()
    {
        decimal total = 0m;
        for (int i = 0; i < Detalles.Length; i++)
            if (Detalles[i] != null) total += Detalles[i].Subtotal;
        MontoTotal = total;
    }

    public string[] SedesParticipantes()
    {
        string[] temp = new string[Detalles.Length];
        int n = 0;
        for (int i = 0; i < Detalles.Length; i++)
        {
            string sede = Detalles[i]?.SedeProveedora ?? "";
            if (string.IsNullOrWhiteSpace(sede)) continue;

            bool existe = false;
            for (int j = 0; j < n; j++)
                if (temp[j] == sede) { existe = true; break; }

            if (!existe) temp[n++] = sede;
        }

        string[] res = new string[n];
        for (int i = 0; i < n; i++) res[i] = temp[i];
        return res;
    }
}

public class Venta
{
    public string IdVenta { get; set; } = "";
    public string IdPedido { get; set; } = "";
    public DateTime FechaEntrega { get; set; } = DateTime.Now;
    public string Sede { get; set; } = "";
    public string DestinoEntrega { get; set; } = "";
    public decimal MontoTotal { get; set; }
    public int TiempoAcumuladoMin { get; set; }
    public decimal Rendimiento { get; set; }
    public DetallePedido[] Detalles { get; set; } = Array.Empty<DetallePedido>();

    public void CalcularRendimiento() =>
        Rendimiento = TiempoAcumuladoMin > 0 ? Math.Round(MontoTotal / TiempoAcumuladoMin, 2) : 0m;
}

public class Ruta
{
    public string Codigo { get; set; } = "";
    public string Origen { get; set; } = "";
    public string Destino { get; set; } = "";
    public int TiempoMin { get; set; }
}
