using System;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC;

// ───────────────────────── Transporte en memoria (solo para pruebas) ─────────────────────────

/// <summary>
/// Simula RabbitMQ dentro del proceso: una cola FIFO por sede (como convitec.cola.XXX), exchange fanout
/// (entrega a todas, incluida la emisora) y direct (entrega a una). Cada mensaje viaja serializado a JSON.
/// </summary>
public sealed class RedMemoria
{
    private readonly TransporteMemoria[] _nodos;
    private readonly string[] _sedes;

    public RedMemoria()
    {
        _sedes = TopologiaRabbit.ObtenerCodigosSedes();
        _nodos = new TransporteMemoria[_sedes.Length];
        for (int i = 0; i < _nodos.Length; i++) _nodos[i] = new TransporteMemoria(this, _sedes[i]);
    }

    public TransporteMemoria De(string sede)
    {
        for (int i = 0; i < _sedes.Length; i++)
            if (_sedes[i] == sede) return _nodos[i];
        throw new ArgumentException($"Sede desconocida: {sede}");
    }

    internal void Fanout(string json)
    {
        for (int i = 0; i < _nodos.Length; i++) _nodos[i].Encolar(json);
    }

    internal void Directo(string sedeDestino, string json)
    {
        for (int i = 0; i < _sedes.Length; i++)
            if (_sedes[i] == sedeDestino) { _nodos[i].Encolar(json); return; }
        // Como RabbitMQ: una routing key sin cola enlazada descarta el mensaje en silencio.
    }

    public void Cerrar()
    {
        for (int i = 0; i < _nodos.Length; i++) _nodos[i].Dispose();
    }
}

public sealed class TransporteMemoria : ITransporteMensajes, IDisposable
{
    private readonly RedMemoria _red;
    private readonly string _sede;
    private readonly Cola<string> _entrada = new();
    private readonly object _l = new();
    private readonly Thread _hilo;
    private bool _pausado;
    private bool _cerrado;

    public TransporteMemoria(RedMemoria red, string sede)
    {
        _red = red;
        _sede = sede;
        _hilo = new Thread(Bucle) { IsBackground = true, Name = $"Memoria-{sede}" };
        _hilo.Start();
    }

    public bool EstaConectado => true;
    public event Action<SobreMensaje>? AlRecibirMensaje;

    public bool PublicarFanout(SobreMensaje sobre)
    {
        sobre.SedeDestino = "";
        if (string.IsNullOrWhiteSpace(sobre.SedeOrigen)) sobre.SedeOrigen = _sede;
        _red.Fanout(sobre.AJson());
        return true;
    }

    public bool PublicarASede(string sedeDestino, SobreMensaje sobre)
    {
        string destino = sedeDestino.Trim().ToUpperInvariant();
        sobre.SedeDestino = destino;
        if (string.IsNullOrWhiteSpace(sobre.SedeOrigen)) sobre.SedeOrigen = _sede;
        _red.Directo(destino, sobre.AJson());
        return true;
    }

    /// <summary>Simula una sede caída: los mensajes se acumulan en su cola (como una cola durable) sin consumirse.</summary>
    public void Pausar() { lock (_l) _pausado = true; }

    public void Reanudar() { lock (_l) { _pausado = false; Monitor.PulseAll(_l); } }

    internal void Encolar(string json)
    {
        lock (_l)
        {
            _entrada.Encolar(json);
            Monitor.PulseAll(_l);
        }
    }

    private void Bucle()
    {
        while (true)
        {
            string json;
            lock (_l)
            {
                while (!_cerrado && (_pausado || _entrada.EstaVacia)) Monitor.Wait(_l);
                if (_cerrado) return;
                json = _entrada.Desencolar();
            }

            if (!SobreMensaje.IntentarDesdeJson(json, out SobreMensaje sobre)) continue;
            try { AlRecibirMensaje?.Invoke(sobre); }
            catch { }
        }
    }

    public void Dispose()
    {
        lock (_l)
        {
            _cerrado = true;
            Monitor.PulseAll(_l);
        }
    }
}

// ───────────────────────── Pruebas manuales del protocolo ─────────────────────────

/// <summary>Se ejecuta con: ./run.sh --prueba-mensajeria [--verbose]. No requiere RabbitMQ.</summary>
public static class PruebasMensajeria
{
    private sealed class SedePrueba
    {
        public SedeConfig Config = new();
        public InventarioLocal Inventario = new();
        public TransporteMemoria Transporte = null!;
        public ServicioMensajeria Servicio = null!;
    }

    private static int _fallos;
    private static int _verificaciones;

    public static async Task<int> EjecutarAsync(bool verboso)
    {
        _fallos = 0;
        _verificaciones = 0;

        var red = new RedMemoria();
        SedePrueba lib = Crear(red, "LIB", verboso, ttlMs: 60000);
        SedePrueba ala = Crear(red, "ALA", verboso, ttlMs: 60000);
        SedePrueba sjo = Crear(red, "SJO", verboso, ttlMs: 400);   // TTL corto para probar expiración
        SedePrueba lim = Crear(red, "LIM", verboso, ttlMs: 60000);

        lib.Inventario.RegistrarProducto(new Producto { Codigo = "P1", Nombre = "Arroz", Categoria = "Granos", PrecioUnitario = 1000m }, 10);
        ala.Inventario.RegistrarProducto(new Producto { Codigo = "P1", Nombre = "Arroz", Categoria = "Granos", PrecioUnitario = 1000m }, 3);
        sjo.Inventario.RegistrarProducto(new Producto { Codigo = "P2", Nombre = "Frijoles", Categoria = "Granos", PrecioUnitario = 1500m }, 5);
        lim.Inventario.RegistrarProducto(new Producto { Codigo = "P3", Nombre = "Atún", Categoria = "Enlatados", PrecioUnitario = 800m }, 4);

        SedePrueba[] todas = { lib, ala, sjo, lim };
        for (int i = 0; i < todas.Length; i++) todas[i].Servicio.Iniciar();

        try
        {
            Titulo("1. Sincronización inicial (snapshot por fanout + solicitud de snapshot)");
            for (int i = 0; i < todas.Length; i++) todas[i].Servicio.PublicarSyncCompleto();
            lib.Servicio.SolicitarSnapshotATodas();
            Verificar(await lib.Servicio.EsperarSincronizacionAsync(3000), "LIB recibió el inventario de las otras 3 sedes");
            Verificar(Catalogo(lib, "P2", "SJO") == 5, "LIB ve P2 en SJO = 5 (vista global)");

            Titulo("2. Pedido multi-sede exitoso: P1 x12 (LIB 10 + ALA 2) y P2 x3 (SJO)");
            LineaReserva[] lineas = Planificar(lib, ("P1", 12), ("P2", 3));
            Verificar(lineas.Length == 3, "El plan usa 3 líneas (LIB, ALA, SJO)");
            ResultadoReserva r1 = await lib.Servicio.SolicitarReservasAsync("PED-001", lineas, () => null);
            Verificar(r1.Exito, "Reserva confirmada: " + r1.Motivo);
            Verificar(Disp(lib, "P1") == 0 && Res(lib, "P1") == 0, "LIB P1: disponible 0, reservado 0");
            Verificar(Disp(ala, "P1") == 1 && Res(ala, "P1") == 0, "ALA P1: disponible 1, reservado 0");
            Verificar(Disp(sjo, "P2") == 2 && Res(sjo, "P2") == 0, "SJO P2: disponible 2, reservado 0");
            Verificar(await Esperar(() => Catalogo(lib, "P1", "ALA") == 1 && Catalogo(lib, "P2", "SJO") == 2, 2000),
                "El fanout actualizó la vista global de LIB");

            Titulo("3. Stock insuficiente en una sede → se libera lo reservado en las demás");
            ResultadoReserva r2 = await lib.Servicio.SolicitarReservasAsync("PED-002", new[]
            {
                new LineaReserva("P1", 1, "ALA"),
                new LineaReserva("P2", 99, "SJO")
            });
            Verificar(r2.Estado == EstadoReserva.RechazadaStock, "Estado RechazadaStock (" + r2.Motivo + ")");
            Verificar(Disp(ala, "P1") == 1 && Res(ala, "P1") == 0, "ALA P1 quedó intacto (liberado)");
            Verificar(Disp(sjo, "P2") == 2 && Res(sjo, "P2") == 0, "SJO P2 quedó intacto");

            Titulo("4. Ruta inalcanzable (validación entre reservar y confirmar) → se libera todo");
            ResultadoReserva r3 = await lib.Servicio.SolicitarReservasAsync("PED-003", new[]
            {
                new LineaReserva("P1", 1, "ALA"),
                new LineaReserva("P3", 2, "LIM")
            }, () => "El destino no es alcanzable desde la sede.");
            Verificar(r3.Estado == EstadoReserva.RechazadaRuta, "Estado RechazadaRuta");
            Verificar(Disp(ala, "P1") == 1 && Res(ala, "P1") == 0, "ALA P1 liberado");
            Verificar(Disp(lim, "P3") == 4 && Res(lim, "P3") == 0, "LIM P3 liberado");

            Titulo("5. Timeout: LIM no responde → se libera ALA; al volver LIM aplica reservar+liberar en orden");
            lim.Transporte.Pausar();
            ResultadoReserva r4 = await lib.Servicio.SolicitarReservasAsync("PED-004", new[]
            {
                new LineaReserva("P1", 1, "ALA"),
                new LineaReserva("P3", 1, "LIM")
            }, null, 500);
            Verificar(r4.Estado == EstadoReserva.RechazadaTimeout, "Estado RechazadaTimeout (" + r4.Motivo + ")");
            Verificar(Disp(ala, "P1") == 1 && Res(ala, "P1") == 0, "ALA P1 liberado tras el timeout");
            lim.Transporte.Reanudar();
            Verificar(await Esperar(() => Disp(lim, "P3") == 4 && Res(lim, "P3") == 0, 2000) , "LIM terminó sin stock retenido");
            await Task.Delay(300);
            Verificar(Disp(lim, "P3") == 4 && Res(lim, "P3") == 0, "LIM P3 sigue en 4 / 0 tras procesar la cola atrasada");

            Titulo("6. LIBERAR llega antes que RESERVAR (lápida): la reserva tardía se rechaza");
            string corr = Guid.NewGuid().ToString("N");
            Inyectar(lib, "SJO", TiposMensaje.LiberarReserva, corr, new PayloadControl { IdPedido = "PED-X", Motivo = "prueba" }.AJson());
            Inyectar(lib, "SJO", TiposMensaje.ReservarStock, corr,
                new PayloadReservar { IdPedido = "PED-X", Items = new[] { new LineaReserva("P2", 1, "SJO") } }.AJson());
            await Task.Delay(400);
            Verificar(Disp(sjo, "P2") == 2 && Res(sjo, "P2") == 0, "SJO P2 no quedó reservado");

            Titulo("7. Expiración por TTL en la sede proveedora (SJO, TTL 400 ms)");
            Inyectar(lib, "SJO", TiposMensaje.ReservarStock, Guid.NewGuid().ToString("N"),
                new PayloadReservar { IdPedido = "PED-Y", Items = new[] { new LineaReserva("P2", 1, "SJO") } }.AJson());
            Verificar(await Esperar(() => Res(sjo, "P2") == 1, 1000), "SJO reservó 1 unidad de P2");
            Verificar(await Esperar(() => Res(sjo, "P2") == 0 && Disp(sjo, "P2") == 2, 4000), "SJO liberó la reserva sola al expirar");

            Titulo("8. Entradas inválidas");
            ResultadoReserva r5 = await lib.Servicio.SolicitarReservasAsync("PED-005", Array.Empty<LineaReserva>());
            Verificar(r5.Estado == EstadoReserva.SolicitudInvalida, "Pedido vacío rechazado");
            ResultadoReserva r6 = await lib.Servicio.SolicitarReservasAsync("PED-006", new[] { new LineaReserva("P1", 1, "XXX") });
            Verificar(r6.Estado == EstadoReserva.SolicitudInvalida, "Sede inexistente rechazada");
            ResultadoReserva r7 = await lib.Servicio.SolicitarReservasAsync("PED-007", new[] { new LineaReserva("NOEXISTE", 1, "ALA") });
            Verificar(r7.Estado == EstadoReserva.RechazadaStock, "Producto inexistente rechazado (" + r7.Motivo + ")");
        }
        finally
        {
            for (int i = 0; i < todas.Length; i++) todas[i].Servicio.Dispose();
            red.Cerrar();
        }

        Console.WriteLine();
        Console.WriteLine(_fallos == 0
            ? $"RESULTADO: {_verificaciones}/{_verificaciones} verificaciones correctas."
            : $"RESULTADO: {_fallos} de {_verificaciones} verificaciones FALLARON.");
        return _fallos == 0 ? 0 : 1;
    }

    // ───────── utilidades de prueba ─────────

    private static SedePrueba Crear(RedMemoria red, string codigo, bool verboso, int ttlMs)
    {
        var s = new SedePrueba { Config = new SedeConfig { CodigoSede = codigo } };
        s.Transporte = red.De(codigo);
        s.Servicio = new ServicioMensajeria(s.Config, s.Transporte, s.Inventario)
        {
            TtlReservaProveedorMs = ttlMs,
            IntervaloLimpiezaMs = 100,
            Logger = verboso ? (Action<string>)(t => Console.WriteLine(t)) : (t => { })
        };
        return s;
    }

    private static LineaReserva[] Planificar(SedePrueba coordinador, params (string codigo, int cantidad)[] pedido)
    {
        var todas = new ArregloDinamico<LineaReserva>(8);
        for (int i = 0; i < pedido.Length; i++)
        {
            if (!coordinador.Servicio.PlanificarAbastecimiento(pedido[i].codigo, pedido[i].cantidad, out LineaReserva[] l, out string motivo))
                throw new InvalidOperationException(motivo);
            for (int k = 0; k < l.Length; k++) todas.Agregar(l[k]);
        }
        return todas.AArreglo();
    }

    private static void Inyectar(SedePrueba desde, string destino, string tipo, string correlacion, string contenido) =>
        desde.Transporte.PublicarASede(destino, new SobreMensaje
        {
            Tipo = tipo,
            IdCorrelacion = correlacion,
            SedeOrigen = desde.Config.CodigoSede,
            Contenido = contenido
        });

    private static ItemInventario Item(SedePrueba s, string codigo) => s.Inventario.ObtenerItems(new[] { codigo })[0];
    private static int Disp(SedePrueba s, string codigo) => Item(s, codigo).CantidadDisponible;
    private static int Res(SedePrueba s, string codigo) => Item(s, codigo).CantidadReservada;

    /// <summary>Disponibilidad de un producto en una sede según la vista global de 'observador'.</summary>
    private static int Catalogo(SedePrueba observador, string codigo, string sede)
    {
        EntradaCatalogo[] cat = observador.Servicio.ObtenerCatalogoGlobal();
        int idx = observador.Servicio.Catalogo.IndiceSede(sede);
        for (int i = 0; i < cat.Length; i++)
            if (cat[i].Codigo == codigo) return cat[i].DisponiblePorSede[idx];
        return -1;
    }

    private static async Task<bool> Esperar(Func<bool> condicion, int timeoutMs)
    {
        long limite = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < limite)
        {
            if (condicion()) return true;
            await Task.Delay(25);
        }
        return condicion();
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
