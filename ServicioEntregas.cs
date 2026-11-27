using System;

namespace ConviTEC;

public sealed class SiguienteEntrega
{
    public bool HayEntrega { get; set; }
    public string Mensaje { get; set; } = "";
    public string UbicacionActual { get; set; } = "";
    public string Destino { get; set; } = "";
    public int TiempoTramoMin { get; set; }
    public int TiempoAcumuladoProyectadoMin { get; set; }
    public string[] Recorrido { get; set; } = Array.Empty<string>();
    public string[] CodigosRutas { get; set; } = Array.Empty<string>();
    public Pedido[] Pedidos { get; set; } = Array.Empty<Pedido>();
    public string[] DestinosInalcanzables { get; set; } = Array.Empty<string>();
}

public sealed class ResultadoEntrega
{
    public bool Exito { get; set; }
    /// <summary>NO_EXISTE, NO_PENDIENTE, NO_ES_SIGUIENTE, INALCANZABLE, SEDE_SIN_GRAFO (vacío si Exito).</summary>
    public string Codigo { get; set; } = "";
    public string Mensaje { get; set; } = "";
    public Venta? Venta { get; set; }
    public int TiempoTramoMin { get; set; }
    public int TiempoAcumuladoMin { get; set; }
    public string UbicacionActual { get; set; } = "";
    public bool RecorridoFinalizado { get; set; }
    public int TiempoTotalRecorridoMin { get; set; }
    public string[] Ruta { get; set; } = Array.Empty<string>();
}

/// <summary>
/// Planificador de entregas: desde la ubicación actual del repartidor calcula Dijkstra hacia los destinos pendientes,
/// elige el más cercano, y al completarse actualiza la ubicación y vuelve a calcular. Varios pedidos al mismo
/// destino se entregan en la misma visita (el tiempo se cuenta una sola vez).
/// </summary>
public sealed class ServicioEntregas
{
    private readonly SedeConfig _cfg;
    private readonly ServicioPedidos _pedidos;
    private readonly ServicioEstadisticasSede _stats;
    private readonly ServicioGrafoDistribucion _grafo;
    private readonly Action<string> _log;
    private readonly object _lock = new();

    private readonly string _ubicacionSede;
    private string _ubicacionActual;
    private int _acumuladoMin;

    public ServicioEntregas(SedeConfig cfg, ServicioPedidos pedidos, ServicioEstadisticasSede stats,
                            ServicioGrafoDistribucion grafo, Action<string> log)
    {
        _cfg = cfg;
        _pedidos = pedidos;
        _stats = stats;
        _grafo = grafo;
        _log = log;
        _ubicacionSede = ResolverVerticeSede(grafo.ObtenerGrafo(), cfg);
        _ubicacionActual = _ubicacionSede;
    }

    public string UbicacionSede => _ubicacionSede;

    public static string ResolverVerticeSede(GrafoMatrizAdyacencia g, SedeConfig cfg)
    {
        string[] candidatos =
        {
            cfg.UbicacionGrafo, cfg.NombreSede,
            QuitarSufijoSede(cfg.UbicacionGrafo), QuitarSufijoSede(cfg.NombreSede),
            QuitarSufijoSede(cfg.NombreSede) + " (Sede)"
        };
        for (int i = 0; i < candidatos.Length; i++)
        {
            int idx = g.IndiceDe(candidatos[i]);
            if (idx >= 0) return g.ObtenerVertice(idx);
        }
        return "";
    }

    private static string QuitarSufijoSede(string s)
    {
        string t = (s ?? "").Trim();
        const string suf = " (Sede)";
        return t.EndsWith(suf, StringComparison.OrdinalIgnoreCase) ? t.Substring(0, t.Length - suf.Length) : t;
    }

    public string UbicacionActual { get { lock (_lock) return _ubicacionActual; } }
    public int AcumuladoMin { get { lock (_lock) return _acumuladoMin; } }

    public void ReiniciarRecorrido()
    {
        lock (_lock)
        {
            _ubicacionActual = _ubicacionSede;
            _acumuladoMin = 0;
        }
        _log("[ENTREGAS] Recorrido reiniciado en la sede.");
    }

    public SiguienteEntrega ObtenerSiguiente()
    {
        lock (_lock) return CalcularSiguiente();
    }

    private SiguienteEntrega CalcularSiguiente()
    {
        var res = new SiguienteEntrega { UbicacionActual = _ubicacionActual };
        if (_ubicacionActual.Length == 0)
        {
            res.Mensaje = "La sede no está registrada en el grafo de distribución.";
            return res;
        }

        Pedido[] pendientes = _pedidos.ObtenerPendientes();
        if (pendientes.Length == 0)
        {
            res.Mensaje = "No hay pedidos pendientes de entrega.";
            return res;
        }

        GrafoMatrizAdyacencia g = _grafo.ObtenerGrafo();
        ResultadoDijkstra dij = MotorDijkstra.Calcular(g, _ubicacionActual);

        string mejorDestino = "";
        int mejorTiempo = GrafoMatrizAdyacencia.Infinito;
        var inalcanzables = new ArregloDinamico<string>(4);

        for (int i = 0; i < pendientes.Length; i++)
        {
            string d = pendientes[i].DestinoEntrega;
            int t = dij.ObtenerDistanciaHacia(d);
            if (t >= GrafoMatrizAdyacencia.Infinito)
            {
                if (inalcanzables.IndiceDe(x => string.Equals(x, d, StringComparison.OrdinalIgnoreCase)) < 0)
                    inalcanzables.Agregar(d);
                continue;
            }
            // '<' estricto: ante empate se conserva el primero en orden de llegada.
            if (t < mejorTiempo)
            {
                mejorTiempo = t;
                mejorDestino = d;
            }
        }
        res.DestinosInalcanzables = inalcanzables.AArreglo();

        if (mejorDestino.Length == 0)
        {
            res.Mensaje = "Hay pedidos pendientes pero ninguno es alcanzable desde la ubicación actual.";
            return res;
        }

        var grupo = new ArregloDinamico<Pedido>(4);
        for (int i = 0; i < pendientes.Length; i++)
            if (string.Equals(pendientes[i].DestinoEntrega, mejorDestino, StringComparison.OrdinalIgnoreCase))
                grupo.Agregar(pendientes[i]);

        int idxDestino = g.IndiceDe(mejorDestino);
        res.HayEntrega = true;
        res.Destino = g.ObtenerVertice(idxDestino);
        res.TiempoTramoMin = mejorTiempo;
        res.TiempoAcumuladoProyectadoMin = _acumuladoMin + mejorTiempo;
        res.Recorrido = dij.ReconstruirCamino(idxDestino, g);
        res.CodigosRutas = dij.ObtenerCodigosRutas(idxDestino, g);
        res.Pedidos = grupo.AArreglo();
        res.Mensaje = $"Siguiente entrega: {res.Destino} ({mejorTiempo} min desde {_ubicacionActual}), {res.Pedidos.Length} pedido(s).";
        return res;
    }

    public ResultadoEntrega Completar(string idPedido)
    {
        lock (_lock)
        {
            if (!_pedidos.IntentarObtener(idPedido, out Pedido pedido))
                return Fallo("NO_EXISTE", $"El pedido '{idPedido}' no existe.");
            if (pedido.Estado != EstadoPedido.Pendiente)
                return Fallo("NO_PENDIENTE", $"El pedido '{idPedido}' no está pendiente (estado: {pedido.Estado}).");
            if (_ubicacionActual.Length == 0)
                return Fallo("SEDE_SIN_GRAFO", "La sede no está registrada en el grafo de distribución.");

            SiguienteEntrega sig = CalcularSiguiente();
            if (!sig.HayEntrega)
                return Fallo("INALCANZABLE", $"El destino '{pedido.DestinoEntrega}' no es alcanzable desde {_ubicacionActual}.");

            if (!string.Equals(sig.Destino, pedido.DestinoEntrega, StringComparison.OrdinalIgnoreCase))
                return Fallo("NO_ES_SIGUIENTE",
                    $"El pedido '{idPedido}' va a '{pedido.DestinoEntrega}', pero el destino más cercano ahora es '{sig.Destino}' ({sig.TiempoTramoMin} min). Entregue primero ese destino.");

            // El tiempo del tramo se suma una sola vez por visita; pedidos adicionales al mismo destino
            // (la ubicación actual ya es ese destino) tienen tramo 0.
            int tramo = sig.TiempoTramoMin < 1 ? 1 : sig.TiempoTramoMin;
            _acumuladoMin += tramo;
            string origenTramo = _ubicacionActual;
            _ubicacionActual = sig.Destino;

            pedido.Estado = EstadoPedido.Entregado;
            Venta venta = _stats.RegistrarVentaEntregada(pedido, _acumuladoMin);
            _pedidos.MarcarEntregado(idPedido, _acumuladoMin);
            _log($"[ENTREGA] {idPedido} entregado en {sig.Destino} (tramo {tramo} min, acumulado {_acumuladoMin} min).");

            var ok = new ResultadoEntrega
            {
                Exito = true,
                Mensaje = $"Pedido {idPedido} entregado en {sig.Destino}.",
                Venta = venta,
                TiempoTramoMin = tramo,
                TiempoAcumuladoMin = _acumuladoMin,
                UbicacionActual = _ubicacionActual,
                Ruta = sig.Recorrido
            };

            // Si ya no quedan entregas alcanzables, el recorrido termina y el repartidor vuelve a la sede.
            SiguienteEntrega resto = CalcularSiguiente();
            bool quedanEnMismoDestino = false;
            for (int i = 0; i < resto.Pedidos.Length; i++)
                if (string.Equals(resto.Pedidos[i].DestinoEntrega, sig.Destino, StringComparison.OrdinalIgnoreCase))
                    quedanEnMismoDestino = true;

            if (!resto.HayEntrega)
            {
                ok.RecorridoFinalizado = true;
                ok.TiempoTotalRecorridoMin = _acumuladoMin;
                ok.Mensaje += $" Recorrido finalizado: tiempo total {_acumuladoMin} min.";
                _log($"[ENTREGA] Recorrido finalizado. Tiempo total: {_acumuladoMin} min.");
                _ubicacionActual = _ubicacionSede;
                _acumuladoMin = 0;
                ok.UbicacionActual = _ubicacionActual;
            }
            else if (quedanEnMismoDestino)
            {
                ok.Mensaje += " Aún hay pedidos para este mismo destino en la misma visita.";
            }
            _ = origenTramo;
            return ok;
        }
    }

    private ResultadoEntrega Fallo(string codigo, string mensaje) => new()
    {
        Exito = false,
        Codigo = codigo,
        Mensaje = mensaje,
        UbicacionActual = _ubicacionActual,
        TiempoAcumuladoMin = _acumuladoMin
    };
}
