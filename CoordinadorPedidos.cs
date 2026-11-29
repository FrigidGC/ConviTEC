using System;
using System.Threading.Tasks;

namespace ConviTEC;

public sealed class LineaSolicitud
{
    public string Codigo { get; set; } = "";
    public int Cantidad { get; set; }
}

/// <summary>Cuerpo de POST /api/pedidos: {"destinoEntrega":"Heredia","items":[{"codigo":"P1","cantidad":3}]}</summary>
public sealed class SolicitudPedido
{
    public string DestinoEntrega { get; set; } = "";
    public LineaSolicitud[] Items { get; set; } = Array.Empty<LineaSolicitud>();

    public static bool IntentarDesdeJson(string json, out SolicitudPedido solicitud, out string error)
    {
        solicitud = new SolicitudPedido();
        error = "";

        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Objeto)
        {
            error = "El cuerpo debe ser un objeto JSON válido.";
            return false;
        }

        string destino = raiz.Cadena("destinoEntrega").Trim();
        if (destino.Length == 0)
        {
            error = "El campo 'destinoEntrega' es obligatorio.";
            return false;
        }

        JsonNodo[] nodos = raiz.Arreglo("items");
        if (nodos.Length == 0)
        {
            error = "El pedido debe incluir al menos un producto en 'items'.";
            return false;
        }

        var items = new LineaSolicitud[nodos.Length];
        for (int i = 0; i < nodos.Length; i++)
        {
            string codigo = nodos[i].Cadena("codigo").Trim();
            int cantidad = nodos[i].Entero("cantidad");
            if (codigo.Length == 0 || cantidad <= 0)
            {
                error = $"El ítem {i + 1} es inválido: requiere 'codigo' y 'cantidad' mayor a cero.";
                return false;
            }
            items[i] = new LineaSolicitud { Codigo = codigo, Cantidad = cantidad };
        }

        solicitud = new SolicitudPedido { DestinoEntrega = destino, Items = items };
        return true;
    }
}

public sealed class ResultadoCrearPedido
{
    public bool Aceptado { get; set; }
    public string Mensaje { get; set; } = "";

    /// <summary>Pedido tal como quedó registrado (Pendiente si fue aceptado, Cancelado con motivo si fue rechazado).</summary>
    public Pedido Pedido { get; set; } = new();

    /// <summary>Estado del protocolo de reserva (Confirmada, RechazadaStock, RechazadaRuta, RechazadaTimeout...).</summary>
    public string EstadoReserva { get; set; } = "";

    public string[] Advertencias { get; set; } = Array.Empty<string>();
}

/// <summary>
/// Caso de uso "registrar un pedido" (POST /api/pedidos). Une las tres capas:
///   1. Negocio: decide de qué sedes sale cada producto y arma el pedido.
///   2. Mensajería: reserva en todas las sedes, y confirma o libera (ServicioMensajeria).
///   3. Distribución: verifica que exista ruta al destino DESPUÉS de reservar (como pide el enunciado), de modo
///      que una ruta inalcanzable provoque la liberación de todo lo reservado.
/// Todo pedido que llega a este punto queda en el historial: aceptado (Pendiente) o rechazado (Cancelado + motivo).
/// </summary>
public sealed class CoordinadorPedidos
{
    private readonly SedeConfig _cfg;
    private readonly ServicioMensajeria _mensajeria;
    private readonly ServicioPedidos _pedidos;
    private readonly ServicioGrafoDistribucion _grafo;
    private readonly string _ubicacionSede;
    private readonly Action<string> _log;

    public CoordinadorPedidos(
        SedeConfig cfg, ServicioMensajeria mensajeria, ServicioPedidos pedidos,
        ServicioGrafoDistribucion grafo, string ubicacionSede, Action<string> log)
    {
        _cfg = cfg;
        _mensajeria = mensajeria;
        _pedidos = pedidos;
        _grafo = grafo;
        _ubicacionSede = ubicacionSede ?? "";
        _log = log;
    }

    public async Task<ResultadoCrearPedido> CrearPedidoAsync(SolicitudPedido solicitud)
    {
        LineaSolicitud[] items = ConsolidarItems(solicitud.Items);
        string destino = NormalizarDestino(solicitud.DestinoEntrega);
        string idPedido = _pedidos.GenerarId();
        _log($"[PEDIDO {idPedido}] Nuevo pedido hacia '{destino}' con {items.Length} producto(s).");

        // 1. Decidir de qué sede sale cada producto (primero la local, luego las demás).
        var lineas = new ArregloDinamico<LineaReserva>(8);
        for (int i = 0; i < items.Length; i++)
        {
            if (!_mensajeria.PlanificarAbastecimiento(items[i].Codigo, items[i].Cantidad, out LineaReserva[] parcial, out string motivo))
                return Rechazar(idPedido, destino, Array.Empty<LineaReserva>(), motivo, "RechazadaStock");

            for (int k = 0; k < parcial.Length; k++) lineas.Agregar(parcial[k]);
        }
        LineaReserva[] plan = lineas.AArreglo();

        // 2. Protocolo de reserva distribuida; la ruta se valida con el stock ya reservado.
        ResultadoReserva reserva = await _mensajeria.SolicitarReservasAsync(idPedido, plan, () => ValidarRuta(destino));

        if (!reserva.Exito)
        {
            ResultadoCrearPedido rechazo = Rechazar(idPedido, destino, plan, reserva.Motivo, reserva.Estado.ToString());
            rechazo.Advertencias = reserva.Advertencias;
            return rechazo;
        }

        // 3. Aceptado: el pedido queda pendiente de entrega.
        Pedido pedido = ConstruirPedido(idPedido, destino, plan);
        pedido.Estado = EstadoPedido.Pendiente;
        pedido.TiempoTrasladoMin = EstimarTiempoDesdeSede(destino);
        Pedido guardado = _pedidos.Registrar(pedido);

        string sedes = string.Join(", ", guardado.SedesParticipantes());
        _log($"[PEDIDO {idPedido}] ACEPTADO. Sedes participantes: {sedes}.");
        return new ResultadoCrearPedido
        {
            Aceptado = true,
            Mensaje = $"Pedido {idPedido} aceptado. Sedes participantes: {sedes}.",
            Pedido = guardado,
            EstadoReserva = reserva.Estado.ToString(),
            Advertencias = reserva.Advertencias
        };
    }

    private ResultadoCrearPedido Rechazar(string idPedido, string destino, LineaReserva[] plan, string motivo, string estadoReserva)
    {
        Pedido pedido = ConstruirPedido(idPedido, destino, plan);
        pedido.Estado = EstadoPedido.Cancelado;
        pedido.MotivoRechazo = motivo;
        Pedido guardado = _pedidos.Registrar(pedido);

        _log($"[PEDIDO {idPedido}] RECHAZADO: {motivo}");
        return new ResultadoCrearPedido
        {
            Aceptado = false,
            Mensaje = $"Pedido {idPedido} rechazado: {motivo}",
            Pedido = guardado,
            EstadoReserva = estadoReserva
        };
    }

    /// <summary>Devuelve null si hay ruta, o la explicación del rechazo.</summary>
    private string? ValidarRuta(string destino)
    {
        if (_ubicacionSede.Length == 0)
            return "La sede no está registrada en el grafo de distribución, no se pueden calcular rutas.";

        GrafoMatrizAdyacencia g = _grafo.ObtenerGrafo();
        int idx = g.IndiceDe(destino);
        if (idx < 0)
            return $"El destino '{destino}' no existe en el mapa de distribución.";

        if (string.Equals(g.ObtenerVertice(idx), _ubicacionSede, StringComparison.OrdinalIgnoreCase))
            return "El destino de entrega no puede ser la propia sede.";

        if (!_grafo.EsDestinoValido(_ubicacionSede, destino))
            return $"El destino '{destino}' es inalcanzable desde {_ubicacionSede}: no existe una ruta en el grafo de distribución.";

        return null;
    }

    private int EstimarTiempoDesdeSede(string destino)
    {
        if (_ubicacionSede.Length == 0) return 0;
        int d = MotorDijkstra.Calcular(_grafo.ObtenerGrafo(), _ubicacionSede).ObtenerDistanciaHacia(destino);
        return d < GrafoMatrizAdyacencia.Infinito ? d : 0;
    }

    private string NormalizarDestino(string destino)
    {
        GrafoMatrizAdyacencia g = _grafo.ObtenerGrafo();
        int idx = g.IndiceDe(destino);
        return idx >= 0 ? g.ObtenerVertice(idx) : destino.Trim();
    }

    private Pedido ConstruirPedido(string idPedido, string destino, LineaReserva[] plan)
    {
        EntradaCatalogo[] catalogo = plan.Length > 0 ? _mensajeria.ObtenerCatalogoGlobal() : Array.Empty<EntradaCatalogo>();
        var detalles = new DetallePedido[plan.Length];
        for (int i = 0; i < plan.Length; i++)
        {
            string nombre = "";
            decimal precio = 0m;
            for (int k = 0; k < catalogo.Length; k++)
            {
                if (string.Equals(catalogo[k].Codigo, plan[i].CodigoProducto, StringComparison.OrdinalIgnoreCase))
                {
                    nombre = catalogo[k].Nombre;
                    precio = catalogo[k].PrecioUnitario;
                    break;
                }
            }

            detalles[i] = new DetallePedido
            {
                CodigoProducto = plan[i].CodigoProducto,
                NombreProducto = nombre,
                Cantidad = plan[i].Cantidad,
                PrecioUnitario = precio,
                SedeProveedora = plan[i].SedeProveedora
            };
        }

        var pedido = new Pedido
        {
            IdPedido = idPedido,
            FechaCreacion = DateTime.Now,
            SedeOrigen = _cfg.CodigoSede,
            DestinoEntrega = destino,
            Detalles = detalles
        };
        pedido.RecalcularTotal();
        return pedido;
    }

    /// <summary>Suma las cantidades de un mismo código repetido en la solicitud.</summary>
    private static LineaSolicitud[] ConsolidarItems(LineaSolicitud[] items)
    {
        var res = new ArregloDinamico<LineaSolicitud>(items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            string codigo = items[i].Codigo.Trim();
            int idx = res.IndiceDe(x => string.Equals(x.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) res[idx].Cantidad += items[i].Cantidad;
            else res.Agregar(new LineaSolicitud { Codigo = codigo, Cantidad = items[i].Cantidad });
        }
        return res.AArreglo();
    }
}
