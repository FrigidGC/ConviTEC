using System;
using System.Globalization;
using System.IO;

namespace ConviTEC;

/// <summary>Serialización JSON de pedidos (la usan la persistencia en pedidos.json y la API REST).</summary>
public static class PedidoJson
{
    public const string FormatoFecha = "yyyy-MM-dd HH:mm:ss";

    public static void Escribir(JsonEscritor w, Pedido p)
    {
        w.AbrirObjeto()
            .Campo("idPedido", p.IdPedido)
            .Campo("fechaCreacion", p.FechaCreacion.ToString(FormatoFecha, CultureInfo.InvariantCulture))
            .Campo("sedeOrigen", p.SedeOrigen)
            .Campo("destinoEntrega", p.DestinoEntrega)
            .Campo("estado", p.Estado.ToString())
            .Campo("motivoRechazo", p.MotivoRechazo)
            .Campo("montoTotal", p.MontoTotal)
            .Campo("tiempoTrasladoMin", p.TiempoTrasladoMin)
            .Propiedad("sedesParticipantes").AbrirArreglo();

        string[] sedes = p.SedesParticipantes();
        for (int i = 0; i < sedes.Length; i++) w.Cadena(sedes[i]);

        w.CerrarArreglo().Propiedad("detalles").AbrirArreglo();
        for (int i = 0; i < p.Detalles.Length; i++)
        {
            DetallePedido d = p.Detalles[i];
            if (d == null) continue;
            w.AbrirObjeto()
                .Campo("codigoProducto", d.CodigoProducto)
                .Campo("nombreProducto", d.NombreProducto)
                .Campo("cantidad", d.Cantidad)
                .Campo("precioUnitario", d.PrecioUnitario)
                .Campo("subtotal", d.Subtotal)
                .Campo("sedeProveedora", d.SedeProveedora)
                .CerrarObjeto();
        }
        w.CerrarArreglo().CerrarObjeto();
    }

    public static string AJson(Pedido p)
    {
        var w = new JsonEscritor();
        Escribir(w, p);
        return w.ToString();
    }

    public static void EscribirArreglo(JsonEscritor w, Pedido[] pedidos)
    {
        w.AbrirArreglo();
        for (int i = 0; i < pedidos.Length; i++) Escribir(w, pedidos[i]);
        w.CerrarArreglo();
    }

    public static string ArregloAJson(Pedido[] pedidos)
    {
        var w = new JsonEscritor();
        EscribirArreglo(w, pedidos);
        return w.ToString();
    }

    public static bool IntentarLeer(JsonNodo n, out Pedido pedido)
    {
        pedido = new Pedido();
        if (n.Tipo != TipoJson.Objeto) return false;

        string id = n.Cadena("idPedido").Trim();
        if (id.Length == 0) return false;

        JsonNodo[] det = n.Arreglo("detalles");
        var detalles = new DetallePedido[det.Length];
        for (int i = 0; i < det.Length; i++)
        {
            detalles[i] = new DetallePedido
            {
                CodigoProducto = det[i].Cadena("codigoProducto").Trim(),
                NombreProducto = det[i].Cadena("nombreProducto").Trim(),
                Cantidad = det[i].Entero("cantidad"),
                PrecioUnitario = det[i].Decimal("precioUnitario"),
                SedeProveedora = det[i].Cadena("sedeProveedora").Trim().ToUpperInvariant()
            };
        }

        DateTime fecha;
        if (!DateTime.TryParseExact(n.Cadena("fechaCreacion"), FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha))
            fecha = DateTime.Now;

        EstadoPedido estado;
        if (!Enum.TryParse(n.Cadena("estado"), true, out estado))
            estado = EstadoPedido.Pendiente;

        pedido = new Pedido
        {
            IdPedido = id,
            FechaCreacion = fecha,
            SedeOrigen = n.Cadena("sedeOrigen").Trim().ToUpperInvariant(),
            DestinoEntrega = n.Cadena("destinoEntrega").Trim(),
            Estado = estado,
            MotivoRechazo = n.Cadena("motivoRechazo"),
            MontoTotal = n.Decimal("montoTotal"),
            TiempoTrasladoMin = n.Entero("tiempoTrasladoMin"),
            Detalles = detalles
        };
        if (pedido.MontoTotal <= 0m) pedido.RecalcularTotal();
        return true;
    }
}

/// <summary>
/// Almacén de pedidos de UNA sede.
///  • Historial (todos los estados): ArbolAVL por IdPedido → búsqueda O(log n) y recorrido ordenado.
///  • Pendientes de entrega: ListaDoblementeEnlazada → alta al final en O(1) y baja de cualquier posición
///    (el pedido que Dijkstra elige no es necesariamente el primero) sin desplazar elementos.
/// Ambas estructuras comparten la MISMA instancia de Pedido; hacia afuera siempre se entregan copias.
/// </summary>
public sealed class ServicioPedidos
{
    private readonly string _codigoSede;
    private readonly ArbolAVL<Pedido> _historial = new();
    private readonly ListaDoblementeEnlazada<Pedido> _pendientes = new();
    private readonly object _lock = new();
    private readonly object _lockArchivo = new();
    private int _consecutivo;

    public ServicioPedidos(string codigoSede)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
            throw new ArgumentException("El código de sede es obligatorio.");
        _codigoSede = codigoSede.Trim().ToUpperInvariant();
    }

    public string? RutaArchivoPersistencia { get; set; }
    public int CantidadHistorial { get { lock (_lock) return _historial.Cantidad; } }
    public int CantidadPendientes { get { lock (_lock) return _pendientes.Cantidad; } }

    /// <summary>Identificador único por sede: PED-SJO-0001, PED-SJO-0002...</summary>
    public string GenerarId()
    {
        lock (_lock) return $"PED-{_codigoSede}-{++_consecutivo:D4}";
    }

    /// <summary>Guarda un pedido (aceptado o rechazado). Si está Pendiente, entra también a la lista de entregas.</summary>
    public Pedido Registrar(Pedido pedido)
    {
        if (pedido == null) throw new ArgumentNullException(nameof(pedido));
        if (string.IsNullOrWhiteSpace(pedido.IdPedido))
            throw new ArgumentException("El pedido debe tener un identificador.");

        Pedido copia = ClonarPedido(pedido);
        copia.IdPedido = copia.IdPedido.Trim();
        if (copia.MontoTotal <= 0m) copia.RecalcularTotal();

        lock (_lock)
        {
            if (_historial.ContieneClave(copia.IdPedido))
                throw new InvalidOperationException($"Ya existe un pedido con id '{copia.IdPedido}'.");

            _historial.InsertarOActualizar(copia.IdPedido, copia);
            if (copia.Estado == EstadoPedido.Pendiente) _pendientes.AgregarFinal(copia);
            ActualizarConsecutivoDesdeId(copia.IdPedido);
        }

        Persistir();
        return ClonarPedido(copia);
    }

    public bool IntentarObtener(string idPedido, out Pedido pedido)
    {
        pedido = new Pedido();
        if (string.IsNullOrWhiteSpace(idPedido)) return false;
        lock (_lock)
        {
            if (!_historial.IntentarBuscar(idPedido, out Pedido? encontrado)) return false;
            pedido = ClonarPedido(encontrado);
            return true;
        }
    }

    /// <summary>Historial completo de la sede (cualquier estado). Ordenado con MergeSort propio por fecha.</summary>
    public Pedido[] ObtenerHistorial(bool masRecientesPrimero = true)
    {
        Pedido[] copia;
        lock (_lock) copia = ClonarArreglo(_historial.RecorridoInOrden());

        if (copia.Length > 1)
        {
            int signo = masRecientesPrimero ? -1 : 1;
            OrdenadorMergeSort.Ordenar(copia, (a, b) =>
            {
                int c = a.FechaCreacion.CompareTo(b.FechaCreacion);
                if (c == 0) c = string.Compare(a.IdPedido, b.IdPedido, StringComparison.OrdinalIgnoreCase);
                return signo * Math.Sign(c);
            });
        }
        return copia;
    }

    /// <summary>Pedidos pendientes en orden de llegada.</summary>
    public Pedido[] ObtenerPendientes()
    {
        lock (_lock) return ClonarArreglo(_pendientes.AArreglo());
    }

    public Pedido[] FiltrarPorEstado(EstadoPedido estado)
    {
        lock (_lock) return ClonarArreglo(_historial.Filtrar(p => p.Estado == estado));
    }

    /// <summary>Marca como entregado un pedido pendiente y lo saca de la lista de entregas.</summary>
    public bool MarcarEntregado(string idPedido, int tiempoAcumuladoMin)
    {
        if (string.IsNullOrWhiteSpace(idPedido)) return false;

        lock (_lock)
        {
            if (!_historial.IntentarBuscar(idPedido, out Pedido? ped) || ped.Estado != EstadoPedido.Pendiente)
                return false;

            ped.Estado = EstadoPedido.Entregado;
            ped.TiempoTrasladoMin = tiempoAcumuladoMin;
            _pendientes.Eliminar(x => ReferenceEquals(x, ped));
        }

        Persistir();
        return true;
    }

    // ───────────── Persistencia (pedidos.json) ─────────────

    public string AJson() => PedidoJson.ArregloAJson(ObtenerHistorial(false));

    public int CargarDesdeJson(string json)
    {
        lock (_lock)
        {
            _historial.Limpiar();
            _pendientes.Limpiar();
            _consecutivo = 0;
        }
        if (string.IsNullOrWhiteSpace(json)) return 0;

        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Arreglo)
            throw new FormatException("El contenido de pedidos.json no es un arreglo JSON válido.");

        JsonNodo[] nodos = raiz.Elementos;
        int cargados = 0;
        lock (_lock)
        {
            for (int i = 0; i < nodos.Length; i++)
            {
                if (!PedidoJson.IntentarLeer(nodos[i], out Pedido p)) continue;
                if (_historial.ContieneClave(p.IdPedido)) continue;

                _historial.InsertarOActualizar(p.IdPedido, p);
                if (p.Estado == EstadoPedido.Pendiente) _pendientes.AgregarFinal(p);
                ActualizarConsecutivoDesdeId(p.IdPedido);
                cargados++;
            }
        }
        return cargados;
    }

    public void GuardarEnArchivo(string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo))
            throw new ArgumentException("La ruta del archivo es obligatoria.");

        string? dir = Path.GetDirectoryName(rutaArchivo);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(rutaArchivo, AJson());
    }

    public int CargarDesdeArchivo(string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo) || !File.Exists(rutaArchivo)) return 0;
        return CargarDesdeJson(File.ReadAllText(rutaArchivo));
    }

    private void Persistir()
    {
        string? ruta = RutaArchivoPersistencia;
        if (string.IsNullOrWhiteSpace(ruta)) return;
        try
        {
            lock (_lockArchivo) GuardarEnArchivo(ruta);
        }
        catch
        {
            // La persistencia no debe tumbar una operación ya aplicada en memoria.
        }
    }

    private void ActualizarConsecutivoDesdeId(string idPedido)
    {
        int guion = idPedido.LastIndexOf('-');
        if (guion >= 0 && guion + 1 < idPedido.Length &&
            int.TryParse(idPedido.Substring(guion + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) &&
            num > _consecutivo)
        {
            _consecutivo = num;
        }
    }

    private static Pedido[] ClonarArreglo(Pedido[] origen)
    {
        if (origen.Length == 0) return Array.Empty<Pedido>();
        var copia = new Pedido[origen.Length];
        for (int i = 0; i < origen.Length; i++) copia[i] = ClonarPedido(origen[i]);
        return copia;
    }

    private static Pedido ClonarPedido(Pedido o)
    {
        var detalles = new DetallePedido[o.Detalles.Length];
        for (int i = 0; i < detalles.Length; i++)
        {
            DetallePedido d = o.Detalles[i];
            detalles[i] = new DetallePedido
            {
                CodigoProducto = d.CodigoProducto,
                NombreProducto = d.NombreProducto,
                Cantidad = d.Cantidad,
                PrecioUnitario = d.PrecioUnitario,
                SedeProveedora = d.SedeProveedora
            };
        }

        return new Pedido
        {
            IdPedido = o.IdPedido,
            FechaCreacion = o.FechaCreacion,
            SedeOrigen = o.SedeOrigen,
            DestinoEntrega = o.DestinoEntrega,
            Estado = o.Estado,
            MotivoRechazo = o.MotivoRechazo,
            MontoTotal = o.MontoTotal,
            TiempoTrasladoMin = o.TiempoTrasladoMin,
            Detalles = detalles
        };
    }
}
