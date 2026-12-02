using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace ConviTEC;

/// <summary>
/// Prueba de extremo a extremo: 4 sedes completas (API HTTP real + mensajería + pedidos + entregas) conectadas por un
/// transporte en memoria. Se ejecuta con: dotnet run -- --prueba-api [--verbose]. No requiere RabbitMQ.
/// </summary>
public static class PruebasApi
{
    private const int PuertoBase = 5711; // LIB 5711, ALA 5712, SJO 5713, LIM 5714
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static int _fallos;
    private static int _verificaciones;

    private static int Puerto(string sede) => sede switch
    {
        "LIB" => PuertoBase,
        "ALA" => PuertoBase + 1,
        "SJO" => PuertoBase + 2,
        _ => PuertoBase + 3
    };

    public static async Task<int> EjecutarAsync(bool verboso)
    {
        _fallos = 0;
        _verificaciones = 0;

        string dir = Path.Combine(Path.GetTempPath(), "convitec_api_" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Action<string> log = verboso ? (Action<string>)(t => Console.WriteLine(t)) : (t => { });

        var red = new RedMemoria();
        string[] codigos = { "LIB", "ALA", "SJO", "LIM" };
        var apps = new AplicacionSede[codigos.Length];

        try
        {
            for (int i = 0; i < codigos.Length; i++)
            {
                SedeConfig cfg = SedeConfig.DesdeArgs(new[] { $"--sede={codigos[i]}", $"--puerto={Puerto(codigos[i])}", $"--dataDir={dir}" });
                apps[i] = new AplicacionSede(cfg, red.De(codigos[i]), log);
                apps[i].Mensajeria.TtlReservaProveedorMs = 60000;
                apps[i].IniciarMensajeria();
                if (!apps[i].IniciarHttp(soloLocal: true))
                {
                    Console.WriteLine($"No se pudo abrir el puerto {cfg.PuertoHttp}.");
                    return 2;
                }
            }

            // ───────────────────────────────────────────────
            Titulo("1. Salud e información");
            (int c, JsonNodo j) = await Enviar("GET", "LIB", "/api/salud");
            Verificar(c == 200 && j.Cadena("sede") == "LIB", "GET /api/salud responde 200 con la sede LIB");
            Verificar(j.Cadena("ubicacionGrafo") == "Liberia (Sede)", "La sede está ubicada en el grafo: " + j.Cadena("ubicacionGrafo"));

            // ───────────────────────────────────────────────
            Titulo("2. Agregar inventario y validaciones");
            (c, j) = await Enviar("POST", "LIB", "/api/inventario/agregar",
                "{\"codigo\":\"P1\",\"nombre\":\"Arroz\",\"categoria\":\"Granos\",\"precioUnitario\":1000,\"cantidad\":10}");
            Verificar(c == 201, "LIB agrega 10 de P1 (201)");
            (c, _) = await Enviar("POST", "ALA", "/api/inventario/agregar",
                "{\"codigo\":\"P1\",\"nombre\":\"Arroz\",\"categoria\":\"Granos\",\"precioUnitario\":1000,\"cantidad\":3}");
            Verificar(c == 201, "ALA agrega 3 de P1 (201)");
            (c, _) = await Enviar("POST", "SJO", "/api/inventario/agregar",
                "{\"codigo\":\"P2\",\"nombre\":\"Frijoles\",\"categoria\":\"Granos\",\"precioUnitario\":1500,\"cantidad\":5}");
            Verificar(c == 201, "SJO agrega 5 de P2 (201)");

            (c, _) = await Enviar("POST", "LIB", "/api/inventario/agregar", "{\"codigo\":\"P1\",\"cantidad\":0}");
            Verificar(c == 400, "Cantidad 0 rechazada (400)");
            (c, _) = await Enviar("POST", "LIB", "/api/inventario/agregar", "{\"codigo\":\"NUEVO\",\"cantidad\":5}");
            Verificar(c == 400, "Producto nuevo sin nombre ni precio rechazado (400)");
            (c, _) = await Enviar("POST", "LIB", "/api/inventario/agregar", "esto no es json");
            Verificar(c == 400, "JSON malformado rechazado (400)");

            (c, j) = await Enviar("GET", "LIB", "/api/inventario/local");
            Verificar(c == 200 && Disponible(j, "P1") == 10, "GET /api/inventario/local de LIB: P1 = 10");

            // ───────────────────────────────────────────────
            Titulo("3. Catálogo global por mensajes (sincronización entre sedes)");
            for (int i = 0; i < apps.Length; i++) apps[i].SincronizarInicial();
            Verificar(await Esperar(async () =>
            {
                (int cc, JsonNodo jj) = await Enviar("GET", "LIB", "/api/catalogo");
                return cc == 200 && TotalCatalogo(jj, "P2") == 5 && TotalCatalogo(jj, "P1") == 13;
            }, 4000), "LIB ve en /api/catalogo: P1 total 13 (LIB 10 + ALA 3) y P2 total 5 (SJO)");

            // ───────────────────────────────────────────────
            Titulo("4. Pedido multi-sede aceptado: P1 x12 a Cañas (LIB 10 + ALA 2)");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cañas\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":12}]}");
            Verificar(c == 201 && j.Bool("aceptado") && j.Cadena("estadoReserva") == "Confirmada", $"Pedido aceptado (201, {j.Cadena("estadoReserva")})");
            JsonNodo ped = j.Obtener("pedido") ?? j;
            string idCanas = ped.Cadena("idPedido");
            Verificar(idCanas == "PED-LIB-0001" && ped.Cadena("estado") == "Pendiente", $"Id {idCanas}, estado {ped.Cadena("estado")}");
            Verificar(ped.Decimal("montoTotal") == 12000m, "Monto total 12000");
            Verificar(ped.Arreglo("sedesParticipantes").Length == 2, "Participan 2 sedes (LIB y ALA)");

            (c, j) = await Enviar("GET", "LIB", "/api/inventario/local");
            Verificar(Disponible(j, "P1") == 0 && Reservado(j, "P1") == 0, "LIB: P1 disponible 0, reservado 0 (descontado definitivamente)");
            (c, j) = await Enviar("GET", "ALA", "/api/inventario/local");
            Verificar(Disponible(j, "P1") == 1 && Reservado(j, "P1") == 0, "ALA: P1 disponible 1, reservado 0");

            // ───────────────────────────────────────────────
            Titulo("5. Destino inalcanzable (Guanacaste aislado): se rechaza y se libera lo reservado");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cartago\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":1}]}");
            Verificar(c == 422 && !j.Bool("aceptado") && j.Cadena("estadoReserva") == "RechazadaRuta", $"Rechazado por ruta (422, {j.Cadena("estadoReserva")})");
            Verificar((j.Obtener("pedido") ?? j).Cadena("motivoRechazo").Contains("inalcanzable"), "El motivo explica que el destino es inalcanzable");
            Verificar(await Esperar(async () =>
            {
                (int cc, JsonNodo jj) = await Enviar("GET", "ALA", "/api/inventario/local");
                return Disponible(jj, "P1") == 1 && Reservado(jj, "P1") == 0;
            }, 3000), "ALA liberó la unidad reservada (P1 = 1, reservado 0)");

            // ───────────────────────────────────────────────
            Titulo("6. Otras entradas inválidas de pedidos");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cañas\",\"items\":[{\"codigo\":\"NOEXISTE\",\"cantidad\":1}]}");
            Verificar(c == 422 && !j.Bool("aceptado"), "Producto inexistente rechazado (422)");
            (c, _) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Cañas\",\"items\":[]}");
            Verificar(c == 400, "Pedido sin items (400)");
            (c, _) = await Enviar("POST", "LIB", "/api/pedidos", "{\"items\":[{\"codigo\":\"P1\",\"cantidad\":1}]}");
            Verificar(c == 400, "Pedido sin destino (400)");
            (c, j) = await Enviar("POST", "LIB", "/api/pedidos", "{\"destinoEntrega\":\"Marte\",\"items\":[{\"codigo\":\"P2\",\"cantidad\":1}]}");
            Verificar(c == 422 && !j.Bool("aceptado"), "Destino inexistente en el mapa rechazado (422)");
            (c, j) = await Enviar("GET", "SJO", "/api/inventario/local");
            Verificar(Disponible(j, "P2") == 5 && Reservado(j, "P2") == 0, "SJO P2 sigue en 5 (todo liberado)");

            // ───────────────────────────────────────────────
            Titulo("7. Consultas de pedidos");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos");
            Verificar(c == 200 && j.Entero("total") == 4, "Historial con 4 pedidos (1 aceptado + 3 rechazados)");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos/pendientes");
            Verificar(c == 200 && j.Entero("total") == 1, "1 pedido pendiente");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos?estado=Cancelado");
            Verificar(c == 200 && j.Entero("total") == 3, "Filtro estado=Cancelado devuelve 3");
            (c, j) = await Enviar("GET", "LIB", "/api/pedidos/" + idCanas);
            Verificar(c == 200 && j.Cadena("idPedido") == idCanas, "GET /api/pedidos/{id}");
            (c, _) = await Enviar("GET", "LIB", "/api/pedidos/PED-LIB-9999");
            Verificar(c == 404, "Pedido inexistente (404)");

            // ───────────────────────────────────────────────
            Titulo("8. Entregas desde Liberia (Dijkstra)");
            (c, j) = await Enviar("GET", "LIB", "/api/entregas/siguiente");
            Verificar(c == 200 && j.Bool("hayEntrega") && j.Cadena("destino") == "Cañas" && j.Entero("tiempoTramoMin") == 65,
                $"Siguiente: {j.Cadena("destino")} a {j.Entero("tiempoTramoMin")} min");
            (c, _) = await Enviar("POST", "LIB", "/api/entregas/completar/PED-LIB-9999");
            Verificar(c == 404, "Completar pedido inexistente (404)");
            (c, j) = await Enviar("POST", "LIB", "/api/entregas/completar/" + idCanas);
            Verificar(c == 200 && j.Entero("tiempoAcumuladoMin") == 65 && j.Bool("recorridoFinalizado"),
                $"Entrega completada: acumulado {j.Entero("tiempoAcumuladoMin")} min, recorrido finalizado");
            (c, _) = await Enviar("POST", "LIB", "/api/entregas/completar/" + idCanas);
            Verificar(c == 409, "Completar un pedido ya entregado (409)");
            (c, j) = await Enviar("GET", "LIB", "/api/entregas/siguiente");
            Verificar(c == 200 && !j.Bool("hayEntrega"), "Ya no hay entregas pendientes");

            // ───────────────────────────────────────────────
            Titulo("9. Ventas y estadísticas");
            (c, j) = await Enviar("GET", "LIB", "/api/ventas");
            Verificar(c == 200 && j.Decimal("ingresosTotalesSede") == 12000m && j.Arreglo("ventas").Length == 1, "Ventas: ingresos 12000, 1 venta");
            (c, j) = await Enviar("GET", "LIB", "/api/estadisticas/producto-estrella");
            Verificar(c == 200 && j.Cadena("codigo") == "P1" && j.Entero("unidadesVendidas") == 12, "Producto estrella: P1 con 12 unidades");
            (c, j) = await Enviar("GET", "LIB", "/api/estadisticas/producto-estrella");
            Verificar(c == 200 && j.Arreglo("ranking").Length == 1 && j.Arreglo("ranking")[0].Cadena("codigo") == "P1",
                "Ranking de productos incluido y ordenado en /api/estadisticas/producto-estrella");
            (c, j) = await Enviar("GET", "LIB", "/api/estadisticas/peores-pedidos?limite=3");
            Verificar(c == 200 && j.Tipo == TipoJson.Arreglo && j.Elementos.Length == 1, "Peores pedidos: arreglo con 1 elemento");
            Verificar(j.Elementos.Length == 1 && j.Elementos[0].Decimal("rendimiento") == Math.Round(12000m / 65m, 2), "Rendimiento = monto / tiempo = " + Math.Round(12000m / 65m, 2));

            // ───────────────────────────────────────────────
            Titulo("10. Orden de entrega óptimo desde Alajuela: Limón (215 min) y Heredia (20 min)");
            await Enviar("POST", "ALA", "/api/inventario/agregar", "{\"codigo\":\"P1\",\"cantidad\":20}");
            (c, j) = await Enviar("POST", "ALA", "/api/pedidos", "{\"destinoEntrega\":\"Limón (Sede)\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":1}]}");
            Verificar(c == 201, $"Pedido a Limón aceptado ({c})");
            string idLimon = (j.Obtener("pedido") ?? j).Cadena("idPedido");
            (c, j) = await Enviar("POST", "ALA", "/api/pedidos", "{\"destinoEntrega\":\"Heredia\",\"items\":[{\"codigo\":\"P1\",\"cantidad\":2}]}");
            Verificar(c == 201, $"Pedido a Heredia aceptado ({c})");
            string idHeredia = (j.Obtener("pedido") ?? j).Cadena("idPedido");

            (c, j) = await Enviar("GET", "ALA", "/api/entregas/siguiente");
            Verificar(c == 200 && j.Cadena("destino") == "Heredia" && j.Entero("tiempoTramoMin") == 20, $"Dijkstra elige {j.Cadena("destino")} ({j.Entero("tiempoTramoMin")} min)");
            (c, j) = await Enviar("POST", "ALA", "/api/entregas/completar/" + idLimon);
            Verificar(c == 409 && j.Cadena("codigo") == "NO_ES_SIGUIENTE", "Entregar Limón primero se rechaza (409 NO_ES_SIGUIENTE)");
            (c, j) = await Enviar("POST", "ALA", "/api/entregas/completar/" + idHeredia);
            Verificar(c == 200 && j.Entero("tiempoAcumuladoMin") == 20 && !j.Bool("recorridoFinalizado"), "Heredia entregado: acumulado 20 min, recorrido sigue");
            (c, j) = await Enviar("GET", "ALA", "/api/entregas/siguiente");
            Verificar(c == 200 && j.Cadena("destino") == "Limón (Sede)" && j.Entero("tiempoTramoMin") == 200,
                $"Recalcula desde Heredia: {j.Cadena("destino")} a {j.Entero("tiempoTramoMin")} min");
            (c, j) = await Enviar("POST", "ALA", "/api/entregas/completar/" + idLimon);
            Verificar(c == 200 && j.Entero("tiempoAcumuladoMin") == 220 && j.Bool("recorridoFinalizado") && j.Entero("tiempoTotalRecorridoMin") == 220,
                $"Limón entregado: tiempo total del recorrido {j.Entero("tiempoTotalRecorridoMin")} min");

            // ───────────────────────────────────────────────
            Titulo("11. Persistencia en archivos y rutas inexistentes");
            Verificar(File.Exists(Path.Combine(dir, "sede_LIB", "pedidos.json")) &&
                      File.Exists(Path.Combine(dir, "sede_LIB", "ventas.json")) &&
                      File.Exists(Path.Combine(dir, "sede_LIB", "inventario.json")),
                "LIB guardó inventario.json, pedidos.json y ventas.json");
            (c, _) = await Enviar("GET", "LIB", "/api/inexistente");
            Verificar(c == 404, "Recurso inexistente (404)");
            (c, _) = await Enviar("DELETE", "LIB", "/api/pedidos");
            Verificar(c == 405, "Método no permitido (405)");
            using (HttpResponseMessage htmlResp = await _http.GetAsync($"http://localhost:{Puerto("LIB")}/"))
            {
                string html = await htmlResp.Content.ReadAsStringAsync();
                Verificar((int)htmlResp.StatusCode == 200 && html.Contains("ConviTEC"), "GET / sirve la interfaz web index.html (200)");
            }
        }
        finally
        {
            for (int i = 0; i < apps.Length; i++) apps[i]?.Dispose();
            red.Cerrar();
            try { Directory.Delete(dir, true); } catch { }
        }

        Console.WriteLine();
        Console.WriteLine(_fallos == 0
            ? $"RESULTADO: {_verificaciones}/{_verificaciones} verificaciones correctas."
            : $"RESULTADO: {_fallos} de {_verificaciones} verificaciones FALLARON.");
        return _fallos == 0 ? 0 : 1;
    }

    // ───────── utilidades ─────────

    private static async Task<(int, JsonNodo)> Enviar(string metodo, string sede, string ruta, string? cuerpo = null)
    {
        var req = new HttpRequestMessage(new HttpMethod(metodo), $"http://localhost:{Puerto(sede)}{ruta}");
        if (cuerpo != null) req.Content = new StringContent(cuerpo, Encoding.UTF8, "application/json");
        using HttpResponseMessage resp = await _http.SendAsync(req);
        string texto = await resp.Content.ReadAsStringAsync();
        JsonNodo.IntentarParsear(texto, out JsonNodo nodo);
        return ((int)resp.StatusCode, nodo);
    }

    private static int Disponible(JsonNodo inv, string codigo) => Campo(inv, codigo, "cantidadDisponible");
    private static int Reservado(JsonNodo inv, string codigo) => Campo(inv, codigo, "cantidadReservada");

    private static int Campo(JsonNodo inv, string codigo, string campo)
    {
        JsonNodo[] prods = inv.Arreglo("productos");
        for (int i = 0; i < prods.Length; i++)
            if (prods[i].Cadena("codigo") == codigo) return prods[i].Entero(campo);
        return -1;
    }

    private static int TotalCatalogo(JsonNodo cat, string codigo)
    {
        JsonNodo[] prods = cat.Arreglo("productos");
        for (int i = 0; i < prods.Length; i++)
            if (prods[i].Cadena("codigo") == codigo) return prods[i].Entero("disponibleTotal");
        return -1;
    }

    private static async Task<bool> Esperar(Func<Task<bool>> condicion, int timeoutMs)
    {
        long limite = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < limite)
        {
            if (await condicion()) return true;
            await Task.Delay(50);
        }
        return await condicion();
    }

    private static void Titulo(string texto)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {texto} ===");
    }

    private static void Verificar(bool condicion, string descripcion)
    {
        _verificaciones++;
        if (!condicion) _fallos++;
        Console.WriteLine($"  [{(condicion ? "OK" : "FALLO")}] {descripcion}");
    }
}
