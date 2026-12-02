using System;
using System.Text;
using System.Threading;

namespace ConviTEC;

public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;
        }
        catch { }

        bool pruebaMensajeria = false, pruebaInventario = false, pruebaDijkstra = false, pruebaApi = false, pruebaTodo = false, verboso = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is "--help" or "-h")
            {
                ImprimirUso();
                return 0;
            }
            if (args[i] == "--prueba-mensajeria") pruebaMensajeria = true;
            if (args[i] == "--prueba-inventario") pruebaInventario = true;
            if (args[i] == "--prueba-api") pruebaApi = true;
            if (args[i] == "--test-dijkstra") pruebaDijkstra = true;
            if (args[i] == "--prueba-todo") pruebaTodo = true;
            if (args[i] == "--verbose") verboso = true;
        }

        if (pruebaTodo)
            return EjecutarTodasLasPruebas(verboso);
        if (pruebaDijkstra)
        {
            PruebasDijkstra.Ejecutar();
            return 0;
        }
        if (pruebaMensajeria)
            return PruebasMensajeria.EjecutarAsync(verboso).GetAwaiter().GetResult();
        if (pruebaInventario)
            return PruebasInventarioAnalitica.Ejecutar();
        if (pruebaApi)
            return PruebasApi.EjecutarAsync(verboso).GetAwaiter().GetResult();

        try
        {
            SedeConfig cfg = SedeConfig.DesdeArgs(args);
            return EjecutarSede(cfg);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            ImprimirUso();
            return 1;
        }
    }

    private static int EjecutarTodasLasPruebas(bool verboso)
    {
        Console.WriteLine("========== SUITE COMPLETA CONVITEC ==========");
        int r1 = PruebasInventarioAnalitica.Ejecutar();
        PruebasDijkstra.Ejecutar();
        int r2 = PruebasMensajeria.EjecutarAsync(verboso).GetAwaiter().GetResult();
        int r3 = PruebasApi.EjecutarAsync(verboso).GetAwaiter().GetResult();

        Console.WriteLine();
        if (r1 == 0 && r2 == 0 && r3 == 0)
        {
            Console.WriteLine("========== TODAS LAS SUITES APROBARON ==========");
            return 0;
        }
        Console.WriteLine("========== ALGUNAS PRUEBAS FALLARON ==========");
        return 1;
    }

    /// <summary>
    /// Arranque real de una sede. Orden: configuración → carga de grafo y archivos → suscripción de mensajería →
    /// servidor HTTP → conexión a RabbitMQ (aquí empieza a usarse RabbitMQ) → sincronización de inventario.
    /// </summary>
    private static int EjecutarSede(SedeConfig cfg)
    {
        Console.WriteLine($"ConviTEC | Sede: {cfg.NombreSede} ({cfg.CodigoSede}) | HTTP :{cfg.PuertoHttp} | RabbitMQ {cfg.RabbitHost}:{cfg.RabbitPuerto} | Datos: {cfg.RutaDatosSede}");

        using AplicacionSede app = AplicacionSede.CrearConRabbit(cfg, Console.WriteLine);

        app.IniciarMensajeria();
        if (!app.IniciarHttp())
        {
            Console.Error.WriteLine($"No se pudo abrir el puerto HTTP {cfg.PuertoHttp}. Cierre el proceso que lo usa o elija otro con --puerto=.");
            return 2;
        }
        app.IniciarConexionRabbit();

        if (app.Http != null && app.Http.PrefijoEscucha.Contains("localhost"))
            Console.WriteLine("AVISO: la API solo es accesible desde esta computadora. Para usarla desde otras máquinas ejecute configurar_red.ps1 como administrador.");

        Console.WriteLine($"Sede lista. Web: http://localhost:{cfg.PuertoHttp}/  |  API: http://localhost:{cfg.PuertoHttp}/api/salud  (Ctrl+C para salir)");

        using var salir = new ManualResetEventSlim(false);
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            salir.Set();
        };
        salir.Wait();

        Console.WriteLine("Cerrando sede...");
        return 0;
    }

    private static void ImprimirUso()
    {
        Console.WriteLine("Uso: dotnet run -- [--sede=LIB|ALA|SJO|LIM] [--puerto=5001] [--rabbitHost=localhost] [--rabbitPuerto=5672] [--rabbitUser=guest] [--rabbitPass=guest] [--dataDir=data]");
        Console.WriteLine("     dotnet run -- --prueba-todo [--verbose]        (ejecuta todas las suites y pruebas exhaustivas)");
        Console.WriteLine("     dotnet run -- --prueba-inventario              (prueba AVL, inventario local, MergeSort y analítica)");
        Console.WriteLine("     dotnet run -- --prueba-mensajeria [--verbose]   (protocolo de reservas en memoria, sin RabbitMQ)");
        Console.WriteLine("     dotnet run -- --prueba-api [--verbose]          (API REST de 4 sedes, concurrencia, reinicio y web)");
        Console.WriteLine("     dotnet run -- --test-dijkstra                  (prueba de grafo y rutas óptimas Dijkstra)");
    }
}