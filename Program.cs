using System;

namespace ConviTEC;

public static class Program
{
    public static int Main(string[] args)
    {
        bool pruebaMensajeria = false, pruebaInventario = false, pruebaDijkstra = false, verboso = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is "--help" or "-h")
            {
                ImprimirUso();
                return 0;
            }
            if (args[i] == "--prueba-mensajeria") pruebaMensajeria = true;
            if (args[i] == "--prueba-inventario") pruebaInventario = true;
            if (args[i] == "--test-dijkstra") pruebaDijkstra = true;
            if (args[i] == "--verbose") verboso = true;
        }

        if (pruebaDijkstra)
        {
            PruebasDijkstra.Ejecutar();
            return 0;
        }
        if (pruebaMensajeria)
            return PruebasMensajeria.EjecutarAsync(verboso).GetAwaiter().GetResult();
        if (pruebaInventario)
            return PruebasInventarioAnalitica.Ejecutar();

        try
        {
            SedeConfig cfg = SedeConfig.DesdeArgs(args);
            Console.WriteLine($"ConviTEC | Sede: {cfg.NombreSede} ({cfg.CodigoSede}) | HTTP :{cfg.PuertoHttp} | RabbitMQ {cfg.RabbitHost}:{cfg.RabbitPuerto} | Datos: {cfg.RutaDatosSede}");
            return 0;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            ImprimirUso();
            return 1;
        }
    }

    private static void ImprimirUso()
    {
        Console.WriteLine("Uso: ./run.sh [--sede=LIB|ALA|SJO|LIM] [--puerto=5001] [--rabbitHost=localhost] [--rabbitPuerto=5672] [--rabbitUser=guest] [--rabbitPass=guest] [--dataDir=data]");
        Console.WriteLine("     ./run.sh --prueba-inventario              (prueba AVL, inventario local, MergeSort y analitica)");
        Console.WriteLine("     ./run.sh --prueba-mensajeria [--verbose]   (prueba del protocolo de reservas en memoria, sin RabbitMQ)");
        Console.WriteLine("     ./run.sh --test-dijkstra                  (prueba de grafo y rutas optimas Dijkstra)");
    }
}