using System;

namespace ConviTEC;

public static class PruebasDijkstra
{
    public static void Ejecutar(string rutaJson = "data/rutas.json")
    {
        Console.WriteLine("======================================================");
        Console.WriteLine("   PRUEBAS DE GRAFO Y DIJKSTRA - CONVITEC (COMMIT 18) ");
        Console.WriteLine("======================================================\n");

        var servicioGrafo = new ServicioGrafoDistribucion(rutaJson);
        GrafoMatrizAdyacencia grafo = servicioGrafo.ObtenerGrafo();

        Console.WriteLine($"[INFO] Grafo cargado: {grafo.CantidadVertices} vértices, {grafo.CantidadAristas} aristas.\n");

        // Detectar si los vértices tienen sufijo "(Sede)" (respaldo) o nombre corto (JSON)
        string sufijo = grafo.IndiceDe("Alajuela (Sede)") >= 0 ? " (Sede)" : "";
        string alajuela = "Alajuela" + sufijo;
        string sanJose  = "San José" + sufijo;
        string limon    = "Limón" + sufijo;
        string liberia  = "Liberia" + sufijo;

        // CASO 1: Valle Central -> Caribe (Alajuela -> Limón = 225 min en 4 tramos)
        ProbarRuta(
            titulo: $"CASO 1: Ruta óptima multi-tramo ({alajuela} -> {limon})",
            servicioGrafo: servicioGrafo,
            origen: alajuela,
            destino: limon,
            esperadoAlcanzable: true,
            distanciaEsperada: 215,
            tramosEsperados: 5
        );

        // CASO 2: Directo R05 (35 min) vs rodeo por Heredia (40 min)
        ProbarRuta(
            titulo: $"CASO 2: Directo vs rodeo ({alajuela} -> {sanJose})",
            servicioGrafo: servicioGrafo,
            origen: alajuela,
            destino: sanJose,
            esperadoAlcanzable: true,
            distanciaEsperada: 35,
            tramosEsperados: 1
        );

        // CASO 3: Subgrafo aislado Guanacaste alcanzable (Liberia -> Cañas = 65 min)
        ProbarRuta(
            titulo: $"CASO 3: Subgrafo Guanacaste alcanzable ({liberia} -> Cañas)",
            servicioGrafo: servicioGrafo,
            origen: liberia,
            destino: "Cañas",
            esperadoAlcanzable: true,
            distanciaEsperada: 65,
            tramosEsperados: 1
        );

        // CASO 4: Subgrafo aislado Guanacaste desconectado (Liberia -> Cartago)
        ProbarRuta(
            titulo: $"CASO 4: Subgrafo Guanacaste desconectado ({liberia} -> Cartago)",
            servicioGrafo: servicioGrafo,
            origen: liberia,
            destino: "Cartago",
            esperadoAlcanzable: false,
            distanciaEsperada: GrafoMatrizAdyacencia.Infinito,
            tramosEsperados: 0
        );

        // CASO 5: Filtro BFS ObtenerDestinosValidos(liberia) == ["Cañas"]
        string[] destinosLiberia = servicioGrafo.ObtenerDestinosValidos(liberia);
        bool filtroOk = destinosLiberia.Length == 1 && destinosLiberia[0] == "Cañas";
        ImprimirResultado(
            $"CASO 5: Filtro BFS ObtenerDestinosValidos(\"{liberia}\") == [\"Cañas\"]",
            filtroOk,
            $"Cantidad devuelta: {destinosLiberia.Length}"
        );

        Console.WriteLine("\n======================================================");
        Console.WriteLine("   FIN DE PRUEBAS DE GRAFO Y DIJKSTRA                 ");
        Console.WriteLine("======================================================");
    }

    private static void ProbarRuta(
        string titulo,
        ServicioGrafoDistribucion servicioGrafo,
        string origen,
        string destino,
        bool esperadoAlcanzable,
        int distanciaEsperada,
        int tramosEsperados)
    {
        bool validoBfs = servicioGrafo.EsDestinoValido(origen, destino);
        ResultadoDijkstra resultado = MotorDijkstra.Calcular(servicioGrafo.ObtenerGrafo(), origen);

        bool alcanzableDijkstra = resultado.EsAlcanzable(destino);
        int distancia = resultado.ObtenerDistanciaHacia(destino);
        Ruta[] camino = resultado.ObtenerCaminoHacia(destino);

        bool paso = (validoBfs == esperadoAlcanzable)
                 && (alcanzableDijkstra == esperadoAlcanzable)
                 && (distancia == distanciaEsperada)
                 && (camino.Length == tramosEsperados);

        string detalle = esperadoAlcanzable
            ? $"Tiempo={distancia} min (esperado {distanciaEsperada}), Tramos={camino.Length}"
            : $"Inalcanzable confirmado (Distancia=Infinito, Tramos={camino.Length})";

        ImprimirResultado(titulo, paso, detalle);

        for (int i = 0; i < camino.Length; i++)
        {
            Console.WriteLine($"      [{camino[i].Codigo}] {camino[i].Origen} -> {camino[i].Destino} ({camino[i].TiempoMin} min)");
        }
        Console.WriteLine();
    }

    private static void ImprimirResultado(string titulo, bool paso, string detalle)
    {
        Console.Write(paso ? "[PASS] " : "[FAIL] ");
        Console.ForegroundColor = paso ? ConsoleColor.Green : ConsoleColor.Red;
        Console.Write(titulo);
        Console.ResetColor();
        Console.WriteLine($" -> {detalle}");
    }
}