using System;

namespace ConviTEC;

public static class Program
{
    public static int Main(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is "--help" or "-h")
            {
                ImprimirUso();
                return 0;
            }
        }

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
    }
}
