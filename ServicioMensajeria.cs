using System;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC;

// ───────────────────────────── Transporte ─────────────────────────────

/// <summary>Abstracción del canal de mensajes entre sedes (RabbitMQ en producción, memoria en pruebas).</summary>
public interface ITransporteMensajes
{
    bool EstaConectado { get; }
    event Action<SobreMensaje>? AlRecibirMensaje;
    bool PublicarFanout(SobreMensaje sobre);
    bool PublicarASede(string sedeDestino, SobreMensaje sobre);
}

/// <summary>Adaptador de GestorConexionRabbitMQ (que no se modifica) a ITransporteMensajes.</summary>
public sealed class TransporteRabbit : ITransporteMensajes
{
    private readonly GestorConexionRabbitMQ _gestor;

    public TransporteRabbit(GestorConexionRabbitMQ gestor)
    {
        _gestor = gestor ?? throw new ArgumentNullException(nameof(gestor));
        _gestor.AlRecibirMensaje += sobre => AlRecibirMensaje?.Invoke(sobre);
    }

    public bool EstaConectado => _gestor.EstaConectado;
    public event Action<SobreMensaje>? AlRecibirMensaje;
    public bool PublicarFanout(SobreMensaje sobre) => _gestor.PublicarFanout(sobre);
    public bool PublicarASede(string sedeDestino, SobreMensaje sobre) => _gestor.PublicarASede(sedeDestino, sobre);
}

// ───────────────────────────── Estado interno ─────────────────────────────

/// <summary>Transacción de reserva en curso del lado COORDINADOR (sede que recibió el pedido).</summary>
internal sealed class TransaccionPendiente
{
    private readonly object _l = new();
    private PayloadRespuesta?[] _respuestas;
    private string _fase = "";
    private int _recibidas;
    private TaskCompletionSource<bool> _espera;

    public string Id { get; }
    public string[] Sedes { get; }

    public TransaccionPendiente(string id, string[] sedes)
    {
        Id = id;
        Sedes = sedes;
        _respuestas = new PayloadRespuesta?[sedes.Length];
        _espera = NuevaEspera();
    }

    public void IniciarFase(string fase)
    {
        lock (_l)
        {
            _fase = fase;
            _respuestas = new PayloadRespuesta?[Sedes.Length];
            _recibidas = 0;
            _espera = NuevaEspera();
        }
    }

    public Task EsperaActual { get { lock (_l) return _espera.Task; } }

    public PayloadRespuesta?[] Respuestas()
    {
        lock (_l) return (PayloadRespuesta?[])_respuestas.Clone();
    }

    /// <summary>Registra la respuesta de una sede. Completa la espera cuando llegaron todas o, en la fase de reserva, al primer rechazo.</summary>
    public void Registrar(string sede, PayloadRespuesta r)
    {
        TaskCompletionSource<bool>? completar = null;
        lock (_l)
        {
            if (r.Fase != _fase) return;
            int idx = Array.IndexOf(Sedes, sede);
            if (idx < 0 || _respuestas[idx] != null) return;

            _respuestas[idx] = r;
            _recibidas++;
            if (_recibidas == Sedes.Length || (_fase == FasesReserva.Reserva && !r.Aceptada))
                completar = _espera;
        }
        completar?.TrySetResult(true);
    }

    private static TaskCompletionSource<bool> NuevaEspera() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

internal enum EstadoReservaLocal { Reservada, Confirmada, Liberada }

/// <summary>Reserva que ESTA sede mantiene como PROVEEDORA para una transacción ajena (o propia).</summary>
internal sealed class ReservaLocal
{
    public string IdTransaccion = "";
    public string IdPedido = "";
    public string SedeSolicitante = "";
    public LineaReserva[] Items = Array.Empty<LineaReserva>();
    public EstadoReservaLocal Estado;
    public long CreadaMs;
    public long CambioEstadoMs;
}

// ───────────────────────────── Servicio ─────────────────────────────

/// <summary>
/// Capa de mensajería de alto nivel de una sede. Tiene dos roles:
///  • COORDINADOR: SolicitarReservasAsync (protocolo de dos fases con correlación, timeout y compensación).
///  • PROVEEDOR: atiende RESERVAR/CONFIRMAR/LIBERAR sobre su inventario local y es la única que lo modifica.
/// Además mantiene la copia del inventario global (fanout + snapshot).
///
/// Colecciones: los pendientes y el libro de reservas son pocos (transacciones en vuelo), por eso se usan
/// ArregloDinamico con búsqueda lineal, que además permite eliminar (el AVL del proyecto no elimina).
/// </summary>
public sealed class ServicioMensajeria : IDisposable
{
    private readonly SedeConfig _cfg;
    private readonly ITransporteMensajes _transporte;
    private readonly IInventarioLocal _inventario;
    private readonly CatalogoGlobal _catalogo;

    private readonly ArregloDinamico<TransaccionPendiente> _pendientes = new(8);
    private readonly object _lockPendientes = new();

    private readonly ArregloDinamico<ReservaLocal> _libro = new(16);
    private readonly object _lockLibro = new();

    private readonly object _lockSecuencia = new();
    private long _secuencia;
    private Timer? _temporizador;
    private bool _iniciado;

    /// <summary>Tiempo máximo que el coordinador espera respuestas de cada fase.</summary>
    public int TimeoutReservaMs { get; set; } = 5000;

    /// <summary>Tiempo tras el cual una sede proveedora libera sola una reserva sin confirmar/liberar (debe ser >> TimeoutReservaMs).</summary>
    public int TtlReservaProveedorMs { get; set; } = 60000;

    public int IntervaloLimpiezaMs { get; set; } = 5000;

    public Action<string> Logger { get; set; } = Console.WriteLine;

    public string CodigoSede => _cfg.CodigoSede;
    public CatalogoGlobal Catalogo => _catalogo;

    public ServicioMensajeria(SedeConfig config, ITransporteMensajes transporte, IInventarioLocal inventario)
    {
        _cfg = config ?? throw new ArgumentNullException(nameof(config));
        _transporte = transporte ?? throw new ArgumentNullException(nameof(transporte));
        _inventario = inventario ?? throw new ArgumentNullException(nameof(inventario));
        _catalogo = new CatalogoGlobal(config.CodigoSede);
    }

    // ───────────── Ciclo de vida ─────────────

    public void Iniciar()
    {
        if (_iniciado) return;
        _iniciado = true;
        _transporte.AlRecibirMensaje += ProcesarMensaje;
        int intervalo = IntervaloLimpiezaMs < 50 ? 50 : IntervaloLimpiezaMs;
        _temporizador = new Timer(_ => LimpiarReservasVencidas(), null, intervalo, intervalo);
        Log("Servicio de mensajería iniciado.");
    }

    public void Detener()
    {
        if (!_iniciado) return;
        _iniciado = false;
        _transporte.AlRecibirMensaje -= ProcesarMensaje;
        _temporizador?.Dispose();
        _temporizador = null;
    }

    public void Dispose() => Detener();

    // ───────────── API pública: sincronización ─────────────

    /// <summary>Publica por fanout el estado actual de los productos indicados (o todo el inventario si no se indica ninguno).</summary>
    public void PublicarSyncInventario(string[]? codigosProducto = null)
    {
        if (codigosProducto == null || codigosProducto.Length == 0)
        {
            PublicarSyncCompleto();
            return;
        }

        // Leer + numerar + publicar bajo el mismo lock: así la secuencia coincide con el orden real de publicación.
        lock (_lockSecuencia)
        {
            ItemInventario[] items = _inventario.ObtenerItems(codigosProducto);
            if (items.Length == 0) return;

            var sobre = new SobreMensaje
            {
                Tipo = TiposMensaje.SyncInventario,
                SedeOrigen = _cfg.CodigoSede,
                Contenido = ConstruirSync(ModosSync.Delta, items)
            };
            bool ok = _transporte.PublicarFanout(sobre);
            Log($"→ SYNC_INVENTARIO (delta, {items.Length} productos) por fanout {(ok ? "" : "(FALLÓ)")}");
        }
    }

    /// <summary>Publica por fanout el inventario local completo (las demás sedes reemplazan su vista de esta sede).</summary>
    public void PublicarSyncCompleto()
    {
        lock (_lockSecuencia)
        {
            var sobre = new SobreMensaje
            {
                Tipo = TiposMensaje.SyncInventario,
                SedeOrigen = _cfg.CodigoSede,
                Contenido = ConstruirSync(ModosSync.Snapshot, _inventario.ObtenerSnapshot())
            };
            bool ok = _transporte.PublicarFanout(sobre);
            Log($"→ SYNC_INVENTARIO (snapshot completo) por fanout {(ok ? "" : "(FALLÓ)")}");
        }
    }

    /// <summary>Pide su inventario completo a cada una de las demás sedes. Las respuestas llegan como SYNC_INVENTARIO dirigido.</summary>
    public void SolicitarSnapshotATodas()
    {
        string idCorrelacion = Guid.NewGuid().ToString("N");
        string[] sedes = _catalogo.Sedes;
        for (int i = 0; i < sedes.Length; i++)
        {
            if (sedes[i] == _cfg.CodigoSede) continue;
            Enviar(TiposMensaje.SolicitarSnapshot, sedes[i], idCorrelacion, "{}");
        }
    }

    /// <summary>Espera (sondeando) hasta que todas las demás sedes hayan enviado datos. Devuelve false si vence el timeout.</summary>
    public async Task<bool> EsperarSincronizacionAsync(int timeoutMs)
    {
        long limite = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < limite)
        {
            if (TodasSincronizadas()) return true;
            await Task.Delay(50);
        }
        return TodasSincronizadas();
    }

    public bool TodasSincronizadas()
    {
        string[] sedes = _catalogo.Sedes;
        for (int i = 0; i < sedes.Length; i++)
            if (sedes[i] != _cfg.CodigoSede && !_catalogo.SedeSincronizada(sedes[i])) return false;
        return true;
    }

    public EntradaCatalogo[] ObtenerCatalogoGlobal() => _catalogo.ObtenerCatalogo(_inventario.ObtenerSnapshot());

    /// <summary>
    /// Decide de qué sedes sale un producto: primero la sede local y luego las demás en orden.
    /// Usa la disponibilidad conocida (puede estar desactualizada: la sede proveedora siempre tiene la última palabra).
    /// </summary>
    public bool PlanificarAbastecimiento(string codigo, int cantidad, out LineaReserva[] lineas, out string motivo)
    {
        lineas = Array.Empty<LineaReserva>();
        motivo = "";
        if (string.IsNullOrWhiteSpace(codigo) || cantidad <= 0)
        {
            motivo = "Producto o cantidad inválidos.";
            return false;
        }

        if (!_catalogo.IntentarObtenerDisponibilidad(codigo, _inventario.ObtenerDisponible(codigo), out int[] porSede))
        {
            motivo = $"El producto '{codigo}' no existe en el catálogo global.";
            return false;
        }

        string[] sedes = _catalogo.Sedes;
        int idxLocal = _catalogo.IndiceSede(_cfg.CodigoSede);
        var res = new ArregloDinamico<LineaReserva>(4);
        int restante = cantidad, totalDisponible = 0;

        for (int k = 0; k < sedes.Length; k++)
        {
            int i = k == 0 ? idxLocal : (k <= idxLocal ? k - 1 : k); // local primero, resto en orden
            totalDisponible += porSede[i];
            if (restante <= 0 || porSede[i] <= 0) continue;
            int tomar = Math.Min(restante, porSede[i]);
            res.Agregar(new LineaReserva(codigo.Trim(), tomar, sedes[i]));
            restante -= tomar;
        }

        if (restante > 0)
        {
            motivo = $"Stock global insuficiente de '{codigo}' (solicitado {cantidad}, disponible {totalDisponible}).";
            return false;
        }
        lineas = res.AArreglo();
        return true;
    }

    // ───────────── API pública: protocolo de reserva (coordinador) ─────────────

    /// <summary>
    /// Ejecuta el protocolo completo para un pedido:
    ///   1. RESERVAR_STOCK a cada sede involucrada (incluida la propia)   2. espera RESPUESTA_RESERVA de todas
    ///   3. validarRuta (opcional; devuelve null si hay ruta, o el motivo del rechazo)
    ///   4. todo OK → CONFIRMAR_RESERVA a todas;  cualquier fallo/timeout → LIBERAR_RESERVA a todas y se rechaza el pedido.
    /// </summary>
    public async Task<ResultadoReserva> SolicitarReservasAsync(
        string idPedido, LineaReserva[] lineas, Func<string?>? validarRuta = null, int? timeoutMs = null)
    {
        int timeout = timeoutMs ?? TimeoutReservaMs;
        string idTx = Guid.NewGuid().ToString("N");

        string? error = ValidarLineas(lineas);
        if (error != null)
            return Resultado(idTx, idPedido, EstadoReserva.SolicitudInvalida, error, Array.Empty<string>());

        AgruparPorSede(lineas, out string[] sedes, out LineaReserva[][] grupos);
        var tx = new TransaccionPendiente(idTx, sedes);
        lock (_lockPendientes) _pendientes.Agregar(tx);

        try
        {
            Log($"[TX {Corto(idTx)}] Pedido {idPedido}: reservando en {string.Join(", ", sedes)} (timeout {timeout} ms)");

            if (!_transporte.EstaConectado)
                return Resultado(idTx, idPedido, EstadoReserva.ErrorMensajeria, "No hay conexión con RabbitMQ.", sedes);

            // Fase 1: reservar
            tx.IniciarFase(FasesReserva.Reserva);
            for (int i = 0; i < sedes.Length; i++)
            {
                string contenido = new PayloadReservar { IdPedido = idPedido, Items = grupos[i] }.AJson();
                if (!Enviar(TiposMensaje.ReservarStock, sedes[i], idTx, contenido))
                    return await AbortarAsync(tx, idPedido, EstadoReserva.ErrorMensajeria,
                        $"No se pudo enviar RESERVAR_STOCK a {sedes[i]}.", timeout);
            }

            await EsperarFaseAsync(tx, timeout);

            PayloadRespuesta?[] resp = tx.Respuestas();
            string? rechazo = null, sinRespuesta = null;
            for (int i = 0; i < sedes.Length; i++)
            {
                if (resp[i] == null) sinRespuesta = sinRespuesta == null ? sedes[i] : sinRespuesta + ", " + sedes[i];
                else if (!resp[i]!.Aceptada && rechazo == null) rechazo = $"{sedes[i]}: {resp[i]!.Motivo}";
            }

            if (rechazo != null)
                return await AbortarAsync(tx, idPedido, EstadoReserva.RechazadaStock, rechazo, timeout);
            if (sinRespuesta != null)
                return await AbortarAsync(tx, idPedido, EstadoReserva.RechazadaTimeout,
                    $"Tiempo agotado esperando respuesta de: {sinRespuesta}.", timeout);

            // Paso intermedio: verificar la ruta con todo el stock ya reservado
            if (validarRuta != null)
            {
                string? motivoRuta;
                try { motivoRuta = validarRuta(); }
                catch (Exception ex) { motivoRuta = $"Error validando la ruta: {ex.Message}"; }

                if (motivoRuta != null)
                    return await AbortarAsync(tx, idPedido, EstadoReserva.RechazadaRuta, motivoRuta, timeout);
            }

            // Fase 2: confirmar
            return await ConfirmarAsync(tx, idPedido, timeout);
        }
        finally
        {
            lock (_lockPendientes)
            {
                int idx = _pendientes.IndiceDe(t => ReferenceEquals(t, tx));
                if (idx >= 0) _pendientes.QuitarEn(idx);
            }
        }
    }

    private async Task<ResultadoReserva> ConfirmarAsync(TransaccionPendiente tx, string idPedido, int timeout)
    {
        string[] sedes = tx.Sedes;
        string contenido = new PayloadControl { IdPedido = idPedido }.AJson();

        tx.IniciarFase(FasesReserva.Confirmacion);
        for (int i = 0; i < sedes.Length; i++)
            Enviar(TiposMensaje.ConfirmarReserva, sedes[i], tx.Id, contenido);

        bool completo = await EsperarFaseAsync(tx, timeout);
        if (!completo)
        {
            // Tras decidir "confirmar" ya no se puede volver atrás: se reintenta a las que no contestaron (es idempotente).
            PayloadRespuesta?[] parcial = tx.Respuestas();
            for (int i = 0; i < sedes.Length; i++)
            {
                if (parcial[i] != null) continue;
                Log($"[TX {Corto(tx.Id)}] Reintentando CONFIRMAR_RESERVA a {sedes[i]}");
                Enviar(TiposMensaje.ConfirmarReserva, sedes[i], tx.Id, contenido);
            }
            await EsperarFaseAsync(tx, timeout);
        }

        var advertencias = new ArregloDinamico<string>(2);
        PayloadRespuesta?[] resp = tx.Respuestas();
        for (int i = 0; i < sedes.Length; i++)
        {
            if (resp[i] == null) advertencias.Agregar($"{sedes[i]} no confirmó (sin ACK); su reserva podría expirar.");
            else if (!resp[i]!.Aceptada) advertencias.Agregar($"{sedes[i]} no pudo confirmar: {resp[i]!.Motivo}");
        }

        string[] adv = advertencias.AArreglo();
        for (int i = 0; i < adv.Length; i++) Log($"[TX {Corto(tx.Id)}] ADVERTENCIA: {adv[i]}");
        Log($"[TX {Corto(tx.Id)}] Pedido {idPedido} CONFIRMADO en {string.Join(", ", sedes)}");

        var r = Resultado(tx.Id, idPedido, EstadoReserva.Confirmada, "", sedes);
        r.Advertencias = adv;
        return r;
    }

    /// <summary>Compensación: LIBERAR_RESERVA a TODAS las sedes involucradas (también a las que no respondieron: su reserva puede llegar tarde).</summary>
    private async Task<ResultadoReserva> AbortarAsync(
        TransaccionPendiente tx, string idPedido, EstadoReserva estado, string motivo, int timeout)
    {
        Log($"[TX {Corto(tx.Id)}] Pedido {idPedido} RECHAZADO ({estado}): {motivo}");

        var advertencias = new ArregloDinamico<string>(2);
        string contenido = new PayloadControl { IdPedido = idPedido, Motivo = motivo }.AJson();

        tx.IniciarFase(FasesReserva.Liberacion);
        for (int i = 0; i < tx.Sedes.Length; i++)
        {
            if (!Enviar(TiposMensaje.LiberarReserva, tx.Sedes[i], tx.Id, contenido))
                advertencias.Agregar($"No se pudo enviar LIBERAR_RESERVA a {tx.Sedes[i]}.");
        }

        if (!await EsperarFaseAsync(tx, Math.Min(timeout, 2000)))
            advertencias.Agregar("No todas las sedes confirmaron la liberación; se liberará por expiración.");

        var r = Resultado(tx.Id, idPedido, estado, motivo, tx.Sedes);
        r.Advertencias = advertencias.AArreglo();
        return r;
    }

    /// <summary>Espera a que la fase actual se complete o venza el timeout. True si se completó.</summary>
    private static async Task<bool> EsperarFaseAsync(TransaccionPendiente tx, int timeoutMs)
    {
        Task espera = tx.EsperaActual;
        using var cts = new CancellationTokenSource();
        Task ganador = await Task.WhenAny(espera, Task.Delay(timeoutMs, cts.Token));
        cts.Cancel();
        return ReferenceEquals(ganador, espera);
    }

    // ───────────── Despacho de mensajes entrantes ─────────────

    private void ProcesarMensaje(SobreMensaje m)
    {
        try
        {
            if (_catalogo.IndiceSede(m.SedeOrigen) < 0)
            {
                Log($"← Mensaje {m.Tipo} descartado: sede origen desconocida '{m.SedeOrigen}'.");
                return;
            }

            switch (m.Tipo)
            {
                case TiposMensaje.RespuestaReserva: ManejarRespuesta(m); break;
                case TiposMensaje.ReservarStock: ManejarReservar(m); break;
                case TiposMensaje.ConfirmarReserva: ManejarConfirmar(m); break;
                case TiposMensaje.LiberarReserva: ManejarLiberar(m); break;
                case TiposMensaje.SyncInventario: ManejarSync(m); break;
                case TiposMensaje.SolicitarSnapshot: ManejarSolicitudSnapshot(m); break;
                default: Log($"← Tipo de mensaje desconocido '{m.Tipo}' de {m.SedeOrigen}."); break;
            }
        }
        catch (Exception ex)
        {
            Log($"ERROR procesando {m.Tipo} de {m.SedeOrigen}: {ex.Message}");
        }
    }

    // ── Rol coordinador ──

    private void ManejarRespuesta(SobreMensaje m)
    {
        TransaccionPendiente? tx;
        lock (_lockPendientes) tx = _pendientes.Buscar(t => t.Id == m.IdCorrelacion);

        if (tx == null)
        {
            Log($"← RESPUESTA_RESERVA huérfana/tardía de {m.SedeOrigen} (corr {Corto(m.IdCorrelacion)}), se ignora.");
            return;
        }
        if (!PayloadRespuesta.IntentarDesdeJson(m.Contenido, out PayloadRespuesta resp))
        {
            Log($"← RESPUESTA_RESERVA con contenido inválido de {m.SedeOrigen}.");
            return;
        }

        Log($"← RESPUESTA_RESERVA {resp.Fase} de {m.SedeOrigen}: {(resp.Aceptada ? "OK" : "RECHAZO - " + resp.Motivo)} (corr {Corto(m.IdCorrelacion)})");
        tx.Registrar(m.SedeOrigen.Trim().ToUpperInvariant(), resp);
    }

    // ── Rol proveedor ──

    private void ManejarReservar(SobreMensaje m)
    {
        Log($"← RESERVAR_STOCK de {m.SedeOrigen} (corr {Corto(m.IdCorrelacion)})");

        bool aceptada;
        string motivo = "";
        string idPedido = "";
        string[] afectados = Array.Empty<string>();

        if (string.IsNullOrWhiteSpace(m.IdCorrelacion) ||
            !PayloadReservar.IntentarDesdeJson(m.Contenido, out PayloadReservar p) || p.Items.Length == 0)
        {
            aceptada = false;
            motivo = "Solicitud de reserva inválida.";
        }
        else
        {
            idPedido = p.IdPedido;
            lock (_lockLibro)
            {
                ReservaLocal? existente = _libro.Buscar(r => r.IdTransaccion == m.IdCorrelacion);
                if (existente != null)
                {
                    // Reintento (idempotente) o llegada tardía de una transacción ya cancelada.
                    aceptada = existente.Estado != EstadoReservaLocal.Liberada;
                    if (!aceptada) motivo = "La transacción ya fue cancelada.";
                }
                else if (ReservarTodo(p.Items, out motivo))
                {
                    aceptada = true;
                    long ahora = Environment.TickCount64;
                    _libro.Agregar(new ReservaLocal
                    {
                        IdTransaccion = m.IdCorrelacion,
                        IdPedido = p.IdPedido,
                        SedeSolicitante = m.SedeOrigen,
                        Items = p.Items,
                        Estado = EstadoReservaLocal.Reservada,
                        CreadaMs = ahora,
                        CambioEstadoMs = ahora
                    });
                    afectados = Codigos(p.Items);
                }
                else aceptada = false;
            }
        }

        ResponderFase(m, FasesReserva.Reserva, aceptada, motivo, idPedido);
        if (afectados.Length > 0) PublicarSyncInventario(afectados);
    }

    private void ManejarConfirmar(SobreMensaje m)
    {
        Log($"← CONFIRMAR_RESERVA de {m.SedeOrigen} (corr {Corto(m.IdCorrelacion)})");
        bool ok;
        string motivo = "";
        string idPedido = PayloadControl.IntentarDesdeJson(m.Contenido, out PayloadControl c) ? c.IdPedido : "";

        lock (_lockLibro)
        {
            ReservaLocal? r = _libro.Buscar(x => x.IdTransaccion == m.IdCorrelacion);
            if (r == null || r.Estado == EstadoReservaLocal.Liberada)
            {
                ok = false;
                motivo = "No existe una reserva vigente para esta transacción (expiró o fue liberada).";
            }
            else
            {
                if (r.Estado == EstadoReservaLocal.Reservada)
                {
                    for (int i = 0; i < r.Items.Length; i++)
                        _inventario.ConfirmarReserva(r.Items[i].CodigoProducto, r.Items[i].Cantidad);
                    r.Estado = EstadoReservaLocal.Confirmada;
                    r.CambioEstadoMs = Environment.TickCount64;
                }
                ok = true;
            }
        }

        ResponderFase(m, FasesReserva.Confirmacion, ok, motivo, idPedido);
    }

    private void ManejarLiberar(SobreMensaje m)
    {
        Log($"← LIBERAR_RESERVA de {m.SedeOrigen} (corr {Corto(m.IdCorrelacion)})");
        bool ok = true;
        string motivo = "";
        string[] afectados = Array.Empty<string>();
        string idPedido = PayloadControl.IntentarDesdeJson(m.Contenido, out PayloadControl c) ? c.IdPedido : "";

        lock (_lockLibro)
        {
            ReservaLocal? r = _libro.Buscar(x => x.IdTransaccion == m.IdCorrelacion);
            long ahora = Environment.TickCount64;

            if (r == null)
            {
                // Lápida: si el RESERVAR llega después, se rechazará.
                _libro.Agregar(new ReservaLocal
                {
                    IdTransaccion = m.IdCorrelacion,
                    IdPedido = idPedido,
                    SedeSolicitante = m.SedeOrigen,
                    Estado = EstadoReservaLocal.Liberada,
                    CreadaMs = ahora,
                    CambioEstadoMs = ahora
                });
            }
            else if (r.Estado == EstadoReservaLocal.Confirmada)
            {
                ok = false;
                motivo = "La reserva ya fue confirmada y no puede liberarse.";
            }
            else if (r.Estado == EstadoReservaLocal.Reservada)
            {
                for (int i = 0; i < r.Items.Length; i++)
                    _inventario.LiberarReserva(r.Items[i].CodigoProducto, r.Items[i].Cantidad);
                r.Estado = EstadoReservaLocal.Liberada;
                r.CambioEstadoMs = ahora;
                afectados = Codigos(r.Items);
            }
        }

        ResponderFase(m, FasesReserva.Liberacion, ok, motivo, idPedido);
        if (afectados.Length > 0) PublicarSyncInventario(afectados);
    }

    /// <summary>Reserva todos los ítems o ninguno (si uno falla, deshace los anteriores). Debe llamarse bajo _lockLibro.</summary>
    private bool ReservarTodo(LineaReserva[] items, out string motivo)
    {
        motivo = "";
        for (int i = 0; i < items.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(items[i].CodigoProducto) || items[i].Cantidad <= 0)
            {
                motivo = "Ítem de reserva inválido.";
            }
            else if (_inventario.IntentarReservar(items[i].CodigoProducto, items[i].Cantidad, out string m))
            {
                continue;
            }
            else motivo = m;

            for (int j = 0; j < i; j++)
                _inventario.LiberarReserva(items[j].CodigoProducto, items[j].Cantidad);
            return false;
        }
        return true;
    }

    private void LimpiarReservasVencidas()
    {
        try
        {
            long ahora = Environment.TickCount64;
            var codigos = new ArregloDinamico<string>(4);

            lock (_lockLibro)
            {
                for (int i = _libro.Cantidad - 1; i >= 0; i--)
                {
                    ReservaLocal r = _libro[i];
                    if (r.Estado == EstadoReservaLocal.Reservada)
                    {
                        if (ahora - r.CreadaMs < TtlReservaProveedorMs) continue;
                        for (int k = 0; k < r.Items.Length; k++)
                        {
                            _inventario.LiberarReserva(r.Items[k].CodigoProducto, r.Items[k].Cantidad);
                            codigos.Agregar(r.Items[k].CodigoProducto);
                        }
                        r.Estado = EstadoReservaLocal.Liberada;
                        r.CambioEstadoMs = ahora;
                        Log($"Reserva {Corto(r.IdTransaccion)} (pedido {r.IdPedido}) EXPIRADA: stock liberado.");
                    }
                    else if (ahora - r.CambioEstadoMs > (long)TtlReservaProveedorMs * 3)
                    {
                        _libro.QuitarEn(i); // se purgan confirmadas/liberadas antiguas
                    }
                }
            }

            if (codigos.Cantidad > 0) PublicarSyncInventario(codigos.AArreglo());
        }
        catch (Exception ex)
        {
            Log($"ERROR en limpieza de reservas: {ex.Message}");
        }
    }

    // ── Sincronización ──

    private void ManejarSync(SobreMensaje m)
    {
        string origen = m.SedeOrigen.Trim().ToUpperInvariant();
        if (origen == _cfg.CodigoSede) return; // eco del fanout propio

        if (!PayloadSync.IntentarDesdeJson(m.Contenido, out PayloadSync sync))
        {
            Log($"← SYNC_INVENTARIO inválido de {origen}.");
            return;
        }
        bool aplicado = _catalogo.AplicarSync(origen, sync);
        Log($"← SYNC_INVENTARIO {sync.Modo} de {origen}: {sync.Items.Length} productos {(aplicado ? "aplicado" : "descartado (obsoleto)")}");
    }

    private void ManejarSolicitudSnapshot(SobreMensaje m)
    {
        string destino = m.SedeOrigen.Trim().ToUpperInvariant();
        if (destino == _cfg.CodigoSede) return;

        Log($"← SOLICITAR_SNAPSHOT de {destino}");
        lock (_lockSecuencia)
        {
            Enviar(TiposMensaje.SyncInventario, destino, m.IdCorrelacion,
                ConstruirSync(ModosSync.Snapshot, _inventario.ObtenerSnapshot()));
        }
    }

    private string ConstruirSync(string modo, ItemInventario[] items)
    {
        var dto = new ItemSync[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            dto[i] = new ItemSync
            {
                Codigo = items[i].Codigo,
                Nombre = items[i].Nombre,
                Descripcion = items[i].Descripcion,
                Categoria = items[i].Categoria,
                Precio = items[i].PrecioUnitario,
                Disponible = items[i].CantidadDisponible
            };
        }
        return new PayloadSync { Modo = modo, Secuencia = SiguienteSecuencia(), Items = dto }.AJson();
    }

    /// <summary>Secuencia monotónica por sede, basada en el reloj: sigue creciendo aunque la sede se reinicie.</summary>
    private long SiguienteSecuencia()
    {
        lock (_lockSecuencia)
        {
            long t = DateTime.UtcNow.Ticks;
            if (t <= _secuencia) t = _secuencia + 1;
            _secuencia = t;
            return t;
        }
    }

    // ───────────── Utilidades ─────────────

    private bool Enviar(string tipo, string sedeDestino, string idCorrelacion, string contenido)
    {
        var sobre = new SobreMensaje
        {
            Tipo = tipo,
            IdCorrelacion = idCorrelacion,
            SedeOrigen = _cfg.CodigoSede,
            Contenido = contenido
        };
        bool ok = _transporte.PublicarASede(sedeDestino, sobre);
        Log($"→ {tipo} a {sedeDestino} (corr {Corto(idCorrelacion)}) {(ok ? "" : "(FALLÓ)")}");
        return ok;
    }

    private void ResponderFase(SobreMensaje origen, string fase, bool aceptada, string motivo, string idPedido)
    {
        string contenido = new PayloadRespuesta { Fase = fase, Aceptada = aceptada, Motivo = motivo, IdPedido = idPedido }.AJson();
        Enviar(TiposMensaje.RespuestaReserva, origen.SedeOrigen.Trim().ToUpperInvariant(), origen.IdCorrelacion, contenido);
    }

    private string? ValidarLineas(LineaReserva[]? lineas)
    {
        if (lineas == null || lineas.Length == 0) return "El pedido no contiene productos.";
        for (int i = 0; i < lineas.Length; i++)
        {
            LineaReserva l = lineas[i];
            if (l == null || string.IsNullOrWhiteSpace(l.CodigoProducto)) return "Hay una línea sin código de producto.";
            if (l.Cantidad <= 0) return $"Cantidad inválida para '{l.CodigoProducto}'.";
            if (_catalogo.IndiceSede(l.SedeProveedora) < 0) return $"Sede proveedora desconocida: '{l.SedeProveedora}'.";
        }
        return null;
    }

    private static void AgruparPorSede(LineaReserva[] lineas, out string[] sedes, out LineaReserva[][] grupos)
    {
        var s = new ArregloDinamico<string>(4);
        var g = new ArregloDinamico<ArregloDinamico<LineaReserva>>(4);

        for (int i = 0; i < lineas.Length; i++)
        {
            string sede = lineas[i].SedeProveedora.Trim().ToUpperInvariant();
            int idx = s.IndiceDe(x => x == sede);
            if (idx < 0)
            {
                s.Agregar(sede);
                g.Agregar(new ArregloDinamico<LineaReserva>(4));
                idx = s.Cantidad - 1;
            }
            g[idx].Agregar(new LineaReserva(lineas[i].CodigoProducto.Trim(), lineas[i].Cantidad, sede));
        }

        sedes = s.AArreglo();
        grupos = new LineaReserva[g.Cantidad][];
        for (int i = 0; i < grupos.Length; i++) grupos[i] = g[i].AArreglo();
    }

    private static string[] Codigos(LineaReserva[] items)
    {
        var c = new string[items.Length];
        for (int i = 0; i < items.Length; i++) c[i] = items[i].CodigoProducto;
        return c;
    }

    private static ResultadoReserva Resultado(string idTx, string idPedido, EstadoReserva estado, string motivo, string[] sedes) =>
        new()
        {
            IdTransaccion = idTx,
            IdPedido = idPedido,
            Estado = estado,
            Motivo = motivo,
            SedesParticipantes = sedes
        };

    private static string Corto(string id) => string.IsNullOrEmpty(id) ? "-" : (id.Length <= 8 ? id : id.Substring(0, 8));

    private void Log(string texto) =>
        Logger($"[{DateTime.Now:HH:mm:ss.fff}] [{_cfg.CodigoSede}] {texto}");
}
