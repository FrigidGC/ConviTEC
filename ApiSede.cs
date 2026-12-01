using System;
using System.Threading.Tasks;

namespace ConviTEC;

/// <summary>
/// Enrutador y controladores de la API REST de una sede. Solo traduce HTTP a llamadas de servicios de negocio;
/// no contiene lógica de reservas ni de rutas.
/// </summary>
public sealed class ApiSede
{
    private readonly SedeConfig _cfg;
    private readonly InventarioLocal _inventario;
    private readonly ServicioMensajeria _mensajeria;
    private readonly ServicioPedidos _pedidos;
    private readonly CoordinadorPedidos _coordinador;
    private readonly ServicioEntregas _entregas;
    private readonly ServicioEstadisticasSede _stats;
    private readonly ServicioGrafoDistribucion _grafo;
    private readonly Func<bool> _rabbitConectado;
    private readonly DateTime _inicio = DateTime.Now;

    public ApiSede(SedeConfig cfg, InventarioLocal inventario, ServicioMensajeria mensajeria, ServicioPedidos pedidos,
                   CoordinadorPedidos coordinador, ServicioEntregas entregas, ServicioEstadisticasSede stats,
                   ServicioGrafoDistribucion grafo, Func<bool> rabbitConectado)
    {
        _cfg = cfg;
        _inventario = inventario;
        _mensajeria = mensajeria;
        _pedidos = pedidos;
        _coordinador = coordinador;
        _entregas = entregas;
        _stats = stats;
        _grafo = grafo;
        _rabbitConectado = rabbitConectado;
    }

    public async Task<RespuestaHttp> ManejarAsync(SolicitudHttp s)
    {
        try
        {
            string[] seg = s.Segmentos;
            if (seg.Length == 0 || !Igual(seg[0], "api"))
                return RespuestaHttp.Error(404, "Ruta no encontrada. Los recursos están bajo /api.", "NO_ENCONTRADO");

            string recurso = seg.Length > 1 ? seg[1].ToLowerInvariant() : "";
            string m = s.Metodo;

            switch (recurso)
            {
                case "info":
                case "salud":
                    return m == "GET" ? Info() : NoPermitido(m);

                case "destinos":
                    return m == "GET" ? Destinos() : NoPermitido(m);

                case "catalogo":
                    return m == "GET" ? Catalogo() : NoPermitido(m);

                case "inventario":
                    if (seg.Length == 3 && Igual(seg[2], "local"))
                        return m == "GET" ? InventarioLocalJson() : NoPermitido(m);
                    if (seg.Length == 3 && Igual(seg[2], "agregar"))
                        return m == "POST" ? AgregarInventario(s.Cuerpo) : NoPermitido(m);
                    break;

                case "pedidos":
                    if (seg.Length == 2)
                    {
                        if (m == "POST") return await CrearPedidoAsync(s.Cuerpo);
                        if (m == "GET") return ListarPedidos(s.Parametro("estado"));
                        return NoPermitido(m);
                    }
                    if (seg.Length == 3 && Igual(seg[2], "pendientes"))
                        return m == "GET" ? Pendientes() : NoPermitido(m);
                    if (seg.Length == 3)
                        return m == "GET" ? PedidoPorId(seg[2]) : NoPermitido(m);
                    break;

                case "entregas":
                    if (seg.Length == 3 && Igual(seg[2], "estado"))
                        return m == "GET" ? EstadoEntregas() : NoPermitido(m);
                    if (seg.Length == 3 && Igual(seg[2], "siguiente"))
                    {
                        if (m == "GET") return SiguienteEntrega();
                        if (m == "POST") return EntregarSiguiente();
                        return NoPermitido(m);
                    }
                    if (seg.Length == 4 && Igual(seg[2], "completar"))
                        return m == "POST" ? CompletarEntrega(seg[3]) : NoPermitido(m);
                    if (seg.Length == 3 && Igual(seg[2], "reiniciar"))
                    {
                        if (m != "POST") return NoPermitido(m);
                        _entregas.ReiniciarRecorrido();
                        return RespuestaHttp.Ok(new JsonEscritor().AbrirObjeto()
                            .Campo("mensaje", "Recorrido reiniciado.")
                            .Campo("ubicacionActual", _entregas.UbicacionActual).CerrarObjeto().ToString());
                    }
                    break;

                case "ventas":
                    return m == "GET" ? RespuestaHttp.Ok(_stats.ObtenerResumenVentasJson()) : NoPermitido(m);

                case "estadisticas":
                    if (m != "GET") return NoPermitido(m);
                    if (seg.Length == 3 && Igual(seg[2], "producto-estrella"))
                        return RespuestaHttp.Ok(_stats.ObtenerProductoEstrella().AJson());
                    if (seg.Length == 3 && Igual(seg[2], "peores-pedidos"))
                    {
                        int limite = 5;
                        string l = s.Parametro("limite");
                        if (l.Length > 0 && (!int.TryParse(l, out limite) || limite < 0))
                            return RespuestaHttp.Error(400, "El parámetro 'limite' debe ser un entero mayor o igual a cero.", "PARAMETRO_INVALIDO");
                        return RespuestaHttp.Ok(_stats.PeoresPedidosAJson(limite));
                    }
                    if (seg.Length == 3 && Igual(seg[2], "ventas"))
                        return RespuestaHttp.Ok(_stats.ObtenerResumenVentasJson());
                    break;
            }

            return RespuestaHttp.Error(404, $"Recurso no encontrado: {s.Metodo} {s.Ruta}", "NO_ENCONTRADO");
        }
        catch (ArgumentException ex)
        {
            return RespuestaHttp.Error(400, ex.Message, "SOLICITUD_INVALIDA");
        }
    }

    private static bool Igual(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static RespuestaHttp NoPermitido(string metodo) =>
        RespuestaHttp.Error(405, $"Método {metodo} no permitido para este recurso.", "METODO_NO_PERMITIDO");

    // ───────────────────────── Información ─────────────────────────

    private RespuestaHttp Info()
    {
        var w = new JsonEscritor().AbrirObjeto()
            .Campo("estado", "activa")
            .Campo("sede", _cfg.CodigoSede)
            .Campo("nombreSede", _cfg.NombreSede)
            .Campo("ubicacionGrafo", _entregas.UbicacionSede)
            .Campo("puertoHttp", _cfg.PuertoHttp)
            .Campo("rabbitConectado", _rabbitConectado())
            .Campo("catalogoSincronizado", _mensajeria.TodasSincronizadas())
            .Campo("productosLocales", _inventario.CantidadProductos)
            .Campo("pedidosTotales", _pedidos.CantidadHistorial)
            .Campo("pedidosPendientes", _pedidos.CantidadPendientes)
            .Campo("ventas", _stats.CantidadVentas)
            .Campo("inicio", _inicio.ToString(PedidoJson.FormatoFecha))
            .Propiedad("sedes").AbrirArreglo();
        EscribirSede(w, "LIB", "Liberia", "Liberia (Sede)");
        EscribirSede(w, "ALA", "Alajuela", "Alajuela (Sede)");
        EscribirSede(w, "SJO", "San José", "San José (Sede)");
        EscribirSede(w, "LIM", "Limón", "Limón (Sede)");
        w.CerrarArreglo().CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private static void EscribirSede(JsonEscritor w, string codigo, string nombre, string ubicacion) =>
        w.AbrirObjeto().Campo("codigo", codigo).Campo("nombre", nombre).Campo("ubicacionGrafo", ubicacion).CerrarObjeto();

    private RespuestaHttp Destinos()
    {
        string origen = _entregas.UbicacionSede;
        string[] destinos = origen.Length > 0 ? _grafo.ObtenerDestinosValidos(origen) : Array.Empty<string>();
        string[] vertices = _grafo.ObtenerGrafo().ObtenerVertices();

        var w = new JsonEscritor().AbrirObjeto().Campo("origen", origen).Propiedad("destinos").AbrirArreglo();
        for (int i = 0; i < destinos.Length; i++) w.Cadena(destinos[i]);
        w.CerrarArreglo().Propiedad("ubicaciones").AbrirArreglo();
        for (int i = 0; i < vertices.Length; i++)
        {
            string v = vertices[i];
            string baseNombre = QuitarSufijoSede(v);
            bool esSede = Igual(baseNombre, "Liberia") || Igual(baseNombre, "Alajuela") ||
                          Igual(baseNombre, "San José") || Igual(baseNombre, "Limón");
            string componente = (Igual(baseNombre, "Liberia") || Igual(baseNombre, "Cañas")) ? "guanacaste" : "centro";
            bool alcanzable = false;
            for (int j = 0; j < destinos.Length; j++)
            {
                if (Igual(destinos[j], v)) { alcanzable = true; break; }
            }
            w.AbrirObjeto()
                .Campo("nombre", v)
                .Campo("componente", componente)
                .Campo("esSede", esSede)
                .Campo("alcanzable", alcanzable)
                .CerrarObjeto();
        }
        w.CerrarArreglo().CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private static string QuitarSufijoSede(string s)
    {
        const string suf = " (Sede)";
        return s.EndsWith(suf, StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - suf.Length) : s;
    }

    // ───────────────────────── Inventario / catálogo ─────────────────────────

    private RespuestaHttp InventarioLocalJson()
    {
        ItemInventario[] items = _inventario.ObtenerSnapshot();
        var w = new JsonEscritor().AbrirObjeto().Campo("sede", _cfg.CodigoSede).Campo("total", items.Length)
            .Propiedad("productos").AbrirArreglo();
        for (int i = 0; i < items.Length; i++)
        {
            ItemInventario it = items[i];
            w.AbrirObjeto()
                .Campo("codigo", it.Codigo)
                .Campo("nombre", it.Nombre)
                .Campo("descripcion", it.Descripcion)
                .Campo("categoria", it.Categoria)
                .Campo("precioUnitario", it.PrecioUnitario)
                .Campo("cantidadDisponible", it.CantidadDisponible)
                .Campo("cantidadReservada", it.CantidadReservada)
                .CerrarObjeto();
        }
        w.CerrarArreglo().CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private RespuestaHttp Catalogo()
    {
        EntradaCatalogo[] cat = _mensajeria.ObtenerCatalogoGlobal();
        string[] sedes = _mensajeria.Catalogo.Sedes;
        var w = new JsonEscritor().AbrirObjeto().Campo("total", cat.Length)
            .Campo("sincronizado", _mensajeria.TodasSincronizadas())
            .Propiedad("productos").AbrirArreglo();
        for (int i = 0; i < cat.Length; i++)
        {
            EntradaCatalogo e = cat[i];
            w.AbrirObjeto()
                .Campo("codigo", e.Codigo)
                .Campo("nombre", e.Nombre)
                .Campo("descripcion", e.Descripcion)
                .Campo("categoria", e.Categoria)
                .Campo("precioUnitario", e.PrecioUnitario)
                .Campo("disponibleTotal", e.DisponibleTotal)
                .Propiedad("disponibilidad").AbrirArreglo();
            for (int k = 0; k < sedes.Length && k < e.DisponiblePorSede.Length; k++)
                w.AbrirObjeto().Campo("sede", sedes[k]).Campo("cantidad", e.DisponiblePorSede[k]).CerrarObjeto();
            w.CerrarArreglo().CerrarObjeto();
        }
        w.CerrarArreglo().CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private RespuestaHttp AgregarInventario(string cuerpo)
    {
        if (!JsonNodo.IntentarParsear(cuerpo, out JsonNodo raiz) || raiz.Tipo != TipoJson.Objeto)
            return RespuestaHttp.Error(400, "El cuerpo debe ser un objeto JSON válido.", "JSON_INVALIDO");

        string codigo = raiz.Cadena("codigo").Trim();
        int cantidad = raiz.Entero("cantidad");
        if (codigo.Length == 0) return RespuestaHttp.Error(400, "El campo 'codigo' es obligatorio.", "SOLICITUD_INVALIDA");
        if (cantidad <= 0) return RespuestaHttp.Error(400, "El campo 'cantidad' debe ser un entero mayor a cero.", "SOLICITUD_INVALIDA");

        var datos = new Producto
        {
            Codigo = codigo,
            Nombre = raiz.Cadena("nombre").Trim(),
            Descripcion = raiz.Cadena("descripcion").Trim(),
            Categoria = raiz.Cadena("categoria").Trim(),
            PrecioUnitario = raiz.Decimal("precioUnitario")
        };

        int disponibleAntes = _inventario.ObtenerDisponible(codigo);
        bool eraNuevo = disponibleAntes < 0;
        int anterior = eraNuevo ? 0 : disponibleAntes;

        if (eraNuevo)
        {
            // Producto nuevo en esta sede: se completa con lo que el catálogo global ya sepa de él.
            EntradaCatalogo[] cat = _mensajeria.ObtenerCatalogoGlobal();
            for (int i = 0; i < cat.Length; i++)
            {
                if (!Igual(cat[i].Codigo, codigo)) continue;
                if (datos.Nombre.Length == 0) datos.Nombre = cat[i].Nombre;
                if (datos.Descripcion.Length == 0) datos.Descripcion = cat[i].Descripcion;
                if (datos.Categoria.Length == 0) datos.Categoria = cat[i].Categoria;
                if (datos.PrecioUnitario <= 0m) datos.PrecioUnitario = cat[i].PrecioUnitario;
                break;
            }

            if (datos.Nombre.Length == 0)
                return RespuestaHttp.Error(400, "Producto nuevo: el campo 'nombre' es obligatorio.", "SOLICITUD_INVALIDA");
            if (datos.PrecioUnitario <= 0m)
                return RespuestaHttp.Error(400, "Producto nuevo: 'precioUnitario' debe ser mayor a cero.", "SOLICITUD_INVALIDA");
        }

        ItemInventario item = _inventario.IncorporarStock(datos, cantidad);
        _mensajeria.PublicarSyncInventario(new[] { item.Codigo });

        string json = new JsonEscritor().AbrirObjeto()
            .Campo("aceptado", true)
            .Campo("mensaje", $"Se agregaron {cantidad} unidad(es) de '{item.Codigo}'.")
            .Campo("anterior", anterior)
            .Campo("nueva", item.CantidadDisponible)
            .Campo("eraNuevo", eraNuevo)
            .Propiedad("producto").AbrirObjeto()
                .Campo("codigo", item.Codigo)
                .Campo("nombre", item.Nombre)
                .Campo("precioUnitario", item.PrecioUnitario)
                .Campo("cantidadDisponible", item.CantidadDisponible)
                .Campo("cantidadReservada", item.CantidadReservada)
            .CerrarObjeto().CerrarObjeto().ToString();
        return RespuestaHttp.Con(201, json);
    }

    // ───────────────────────── Pedidos ─────────────────────────

    private async Task<RespuestaHttp> CrearPedidoAsync(string cuerpo)
    {
        if (!SolicitudPedido.IntentarDesdeJson(cuerpo, out SolicitudPedido sol, out string error))
            return RespuestaHttp.Error(400, error, "SOLICITUD_INVALIDA");

        ResultadoCrearPedido r = await _coordinador.CrearPedidoAsync(sol);

        var w = new JsonEscritor().AbrirObjeto()
            .Campo("aceptado", r.Aceptado)
            .Campo("mensaje", r.Mensaje)
            .Campo("estadoReserva", r.EstadoReserva)
            .Propiedad("advertencias").AbrirArreglo();
        for (int i = 0; i < r.Advertencias.Length; i++) w.Cadena(r.Advertencias[i]);
        w.CerrarArreglo().Propiedad("pedido");
        PedidoJson.Escribir(w, r.Pedido);
        w.CerrarObjeto();
        return RespuestaHttp.Con(r.Aceptado ? 201 : 422, w.ToString());
    }

    private RespuestaHttp ListarPedidos(string estado)
    {
        Pedido[] lista;
        if (estado.Length == 0) lista = _pedidos.ObtenerHistorial();
        else if (Enum.TryParse(estado, true, out EstadoPedido e) && Enum.IsDefined(typeof(EstadoPedido), e))
            lista = _pedidos.FiltrarPorEstado(e);
        else
            return RespuestaHttp.Error(400, "Estado inválido. Use: Pendiente, Entregado o Cancelado.", "PARAMETRO_INVALIDO");

        return RespuestaHttp.Ok(Envolver(lista));
    }

    private RespuestaHttp Pendientes() => RespuestaHttp.Ok(Envolver(_pedidos.ObtenerPendientes()));

    private static string Envolver(Pedido[] pedidos)
    {
        var w = new JsonEscritor().AbrirObjeto().Campo("total", pedidos.Length).Propiedad("pedidos");
        PedidoJson.EscribirArreglo(w, pedidos);
        return w.CerrarObjeto().ToString();
    }

    private RespuestaHttp PedidoPorId(string id)
    {
        if (!_pedidos.IntentarObtener(id, out Pedido p))
            return RespuestaHttp.Error(404, $"El pedido '{id}' no existe.", "NO_ENCONTRADO");
        return RespuestaHttp.Ok(PedidoJson.AJson(p));
    }

    // ───────────────────────── Entregas ─────────────────────────

    private RespuestaHttp EstadoEntregas()
    {
        EstadoEntregas est = _entregas.ObtenerEstado();
        var w = new JsonEscritor().AbrirObjeto()
            .Campo("ubicacionActual", est.UbicacionActual)
            .Campo("tiempoTotalMin", est.TiempoTotalMin)
            .Propiedad("pasos").AbrirArreglo();
        for (int i = 0; i < est.Pasos.Length; i++) EscribirPaso(w, est.Pasos[i]);
        w.CerrarArreglo().Propiedad("pendientes").AbrirArreglo();
        for (int i = 0; i < est.Pendientes.Length; i++)
        {
            PendienteConTiempo p = est.Pendientes[i];
            w.AbrirObjeto()
                .Campo("minutos", p.Minutos.HasValue ? p.Minutos.Value : -1)
                .Propiedad("pedido");
            PedidoJson.Escribir(w, p.Pedido);
            w.CerrarObjeto();
        }
        w.CerrarArreglo().CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private RespuestaHttp EntregarSiguiente()
    {
        ResultadoPasoEntrega res = _entregas.EntregarSiguienteParada();
        var w = new JsonEscritor().AbrirObjeto()
            .Campo("terminado", res.Terminado)
            .Campo("motivo", res.Motivo)
            .Campo("tiempoTotalMin", res.TiempoTotalMin)
            .Propiedad("inalcanzables").AbrirArreglo();
        for (int i = 0; i < res.Inalcanzables.Length; i++) w.Cadena(res.Inalcanzables[i]);
        w.CerrarArreglo();
        if (res.Paso != null)
        {
            w.Propiedad("paso");
            EscribirPaso(w, res.Paso);
        }
        w.CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private static void EscribirPaso(JsonEscritor w, PasoEntrega p)
    {
        w.AbrirObjeto()
            .Campo("desde", p.Desde)
            .Campo("hasta", p.Hasta)
            .Campo("tiempoTramoMin", p.TiempoTramoMin)
            .Campo("tiempoAcumuladoMin", p.TiempoAcumuladoMin)
            .Propiedad("camino").AbrirArreglo();
        for (int i = 0; i < p.Camino.Length; i++) w.Cadena(p.Camino[i]);
        w.CerrarArreglo().Propiedad("pedidos").AbrirArreglo();
        for (int i = 0; i < p.Pedidos.Length; i++) w.Cadena(p.Pedidos[i]);
        w.CerrarArreglo().CerrarObjeto();
    }

    private RespuestaHttp SiguienteEntrega()
    {
        SiguienteEntrega sig = _entregas.ObtenerSiguiente();
        var w = new JsonEscritor().AbrirObjeto()
            .Campo("hayEntrega", sig.HayEntrega)
            .Campo("mensaje", sig.Mensaje)
            .Campo("ubicacionActual", sig.UbicacionActual)
            .Campo("destino", sig.Destino)
            .Campo("tiempoTramoMin", sig.TiempoTramoMin)
            .Campo("tiempoAcumuladoProyectadoMin", sig.TiempoAcumuladoProyectadoMin)
            .Propiedad("recorrido").AbrirArreglo();
        for (int i = 0; i < sig.Recorrido.Length; i++) w.Cadena(sig.Recorrido[i]);
        w.CerrarArreglo().Propiedad("codigosRutas").AbrirArreglo();
        for (int i = 0; i < sig.CodigosRutas.Length; i++) w.Cadena(sig.CodigosRutas[i]);
        w.CerrarArreglo().Propiedad("destinosInalcanzables").AbrirArreglo();
        for (int i = 0; i < sig.DestinosInalcanzables.Length; i++) w.Cadena(sig.DestinosInalcanzables[i]);
        w.CerrarArreglo().Propiedad("pedidos");
        PedidoJson.EscribirArreglo(w, sig.Pedidos);
        w.CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private RespuestaHttp CompletarEntrega(string idPedido)
    {
        ResultadoEntrega r = _entregas.Completar(idPedido);
        if (!r.Exito)
        {
            int codigo = r.Codigo switch
            {
                "NO_EXISTE" => 404,
                "NO_PENDIENTE" => 409,
                "NO_ES_SIGUIENTE" => 409,
                "INALCANZABLE" => 422,
                _ => 500
            };
            return RespuestaHttp.Error(codigo, r.Mensaje, r.Codigo);
        }

        var w = new JsonEscritor().AbrirObjeto()
            .Campo("mensaje", r.Mensaje)
            .Campo("tiempoTramoMin", r.TiempoTramoMin)
            .Campo("tiempoAcumuladoMin", r.TiempoAcumuladoMin)
            .Campo("ubicacionActual", r.UbicacionActual)
            .Campo("recorridoFinalizado", r.RecorridoFinalizado)
            .Campo("tiempoTotalRecorridoMin", r.TiempoTotalRecorridoMin)
            .Propiedad("ruta").AbrirArreglo();
        for (int i = 0; i < r.Ruta.Length; i++) w.Cadena(r.Ruta[i]);
        w.CerrarArreglo().Propiedad("venta");
        if (r.Venta != null) EscribirVenta(w, r.Venta); else w.AbrirObjeto().CerrarObjeto();
        w.CerrarObjeto();
        return RespuestaHttp.Ok(w.ToString());
    }

    private static void EscribirVenta(JsonEscritor w, Venta v)
    {
        w.AbrirObjeto()
            .Campo("idVenta", v.IdVenta)
            .Campo("idPedido", v.IdPedido)
            .Campo("fechaEntrega", v.FechaEntrega.ToString(PedidoJson.FormatoFecha))
            .Campo("sede", v.Sede)
            .Campo("destinoEntrega", v.DestinoEntrega)
            .Campo("montoTotal", v.MontoTotal)
            .Campo("tiempoAcumuladoMin", v.TiempoAcumuladoMin)
            .Campo("rendimiento", v.Rendimiento)
            .CerrarObjeto();
    }
}
