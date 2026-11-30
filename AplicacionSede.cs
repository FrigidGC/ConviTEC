using System;
using System.IO;
using System.Threading;

namespace ConviTEC;

/// <summary>
/// Raíz de composición de una sede: crea y conecta todas las capas
/// (inventario → mensajería → pedidos/entregas → API HTTP) y administra la conexión a RabbitMQ.
/// Recibe el transporte por parámetro: RabbitMQ real en producción, memoria en las pruebas.
/// </summary>
public sealed class AplicacionSede : IDisposable
{
    private readonly Action<string> _log;
    private readonly GestorConexionRabbitMQ? _gestor;
    private readonly ITransporteMensajes _transporte;
    private Thread? _hiloReconexion;
    private volatile bool _activa;

    public SedeConfig Config { get; }
    public InventarioLocal Inventario { get; } = new();
    public ServicioPedidos Pedidos { get; }
    public ServicioEstadisticasSede Estadisticas { get; }
    public ServicioGrafoDistribucion Grafo { get; }
    public ServicioMensajeria Mensajeria { get; }
    public CoordinadorPedidos Coordinador { get; }
    public ServicioEntregas Entregas { get; }
    public ApiSede Api { get; }
    public ServidorHttp? Http { get; private set; }

    /// <summary>Sede conectada a RabbitMQ real (todavía NO se conecta: eso lo hace IniciarConexionRabbit).</summary>
    public static AplicacionSede CrearConRabbit(SedeConfig cfg, Action<string> log)
    {
        var gestor = new GestorConexionRabbitMQ(cfg);
        return new AplicacionSede(cfg, new TransporteRabbit(gestor), log, gestor);
    }

    public AplicacionSede(SedeConfig cfg, ITransporteMensajes transporte, Action<string> log, GestorConexionRabbitMQ? gestor = null)
    {
        Config = cfg;
        _transporte = transporte;
        _gestor = gestor;
        _log = log;

        // 1. Grafo de distribución (si falta el archivo, la clase del compañero usa el mapa oficial de respaldo).
        Grafo = new ServicioGrafoDistribucion(cfg.RutaRutasJson);

        // 2. Estado persistido en archivos locales (se carga ANTES de activar la persistencia automática).
        Directory.CreateDirectory(cfg.RutaDatosSede);
        string rutaInv = Path.Combine(cfg.RutaDatosSede, "inventario.json");
        string rutaPed = Path.Combine(cfg.RutaDatosSede, "pedidos.json");
        string rutaVen = Path.Combine(cfg.RutaDatosSede, "ventas.json");

        int inv = Inventario.CargarDesdeArchivo(rutaInv);
        Inventario.RutaArchivoPersistencia = rutaInv;

        Pedidos = new ServicioPedidos(cfg.CodigoSede);
        int ped = Pedidos.CargarDesdeArchivo(rutaPed);
        Pedidos.RutaArchivoPersistencia = rutaPed;

        Estadisticas = new ServicioEstadisticasSede(cfg.CodigoSede);
        int ven = Estadisticas.CargarDesdeArchivo(rutaVen);
        Estadisticas.RutaArchivoPersistencia = rutaVen;

        _log($"[SEDE {cfg.CodigoSede}] Datos cargados: {inv} producto(s), {ped} pedido(s), {ven} venta(s).");

        // 3. Mensajería, pedidos y entregas.
        Mensajeria = new ServicioMensajeria(cfg, transporte, Inventario) { Logger = log };
        Entregas = new ServicioEntregas(cfg, Pedidos, Estadisticas, Grafo, log);
        if (Entregas.UbicacionSede.Length == 0)
            _log($"[SEDE {cfg.CodigoSede}] ADVERTENCIA: '{cfg.UbicacionGrafo}' no existe en el grafo; los pedidos serán rechazados por ruta.");

        Coordinador = new CoordinadorPedidos(cfg, Mensajeria, Pedidos, Grafo, Entregas.UbicacionSede, log);
        Api = new ApiSede(cfg, Inventario, Mensajeria, Pedidos, Coordinador, Entregas, Estadisticas, Grafo,
                          () => _transporte.EstaConectado);
    }

    /// <summary>Se suscribe a los mensajes. Debe hacerse ANTES de conectar a RabbitMQ (los mensajes se confirman al recibirlos).</summary>
    public void IniciarMensajeria() => Mensajeria.Iniciar();

    public bool IniciarHttp(bool soloLocal = false)
    {
        Http = new ServidorHttp(Config.PuertoHttp, Api.ManejarAsync, _log, soloLocal);
        return Http.Iniciar();
    }

    /// <summary>Publica mi inventario y pide el de las demás sedes.</summary>
    public void SincronizarInicial()
    {
        Mensajeria.PublicarSyncCompleto();
        Mensajeria.SolicitarSnapshotATodas();
    }

    /// <summary>Hilo que conecta (y reconecta cada 3 s) a RabbitMQ. En cada conexión nueva sincroniza el inventario.</summary>
    public void IniciarConexionRabbit()
    {
        if (_gestor == null || _hiloReconexion != null) return;
        _activa = true;
        _hiloReconexion = new Thread(BucleConexion) { IsBackground = true, Name = $"Conexion-{Config.CodigoSede}" };
        _hiloReconexion.Start();
    }

    private void BucleConexion()
    {
        bool avisoCaida = false;
        bool estabaConectado = false;
        while (_activa)
        {
            if (estabaConectado && !_gestor!.EstaConectado)
            {
                _log("[RABBIT] Conexión perdida. Se intentará reconectar...");
                estabaConectado = false;
            }

            if (!_gestor!.EstaConectado)
            {
                if (_gestor.IntentarConectar(3000))
                {
                    _log($"[RABBIT] Conectado a {Config.RabbitHost}:{Config.RabbitPuerto}. Cola local: {_gestor.ColaLocal}");
                    avisoCaida = false;
                    estabaConectado = true;
                    try { SincronizarInicial(); }
                    catch (Exception ex) { _log($"[RABBIT] Error en sincronización inicial: {ex.Message}"); }
                }
                else if (!avisoCaida)
                {
                    _log($"[RABBIT] Sin conexión ({_gestor.UltimoError}). Reintentando cada 3 s...");
                    avisoCaida = true;
                }
            }
            Thread.Sleep(3000);
        }
    }

    public void Dispose()
    {
        _activa = false;
        Http?.Dispose();
        Mensajeria.Dispose();
        _gestor?.Dispose();
    }
}