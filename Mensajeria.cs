using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace ConviTEC;

public static class TopologiaRabbit
{
    public const string ExchangeInventario = "convitec.fanout.inventario";
    public const string ExchangeDirectoSedes = "convitec.direct.sedes";

    private static readonly string[] _sedes = { "LIB", "ALA", "SJO", "LIM" };

    public static string[] ObtenerCodigosSedes()
    {
        var copia = new string[_sedes.Length];
        for (int i = 0; i < _sedes.Length; i++) copia[i] = _sedes[i];
        return copia;
    }

    public static string ColaDeSede(string codigoSede)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
            throw new ArgumentException("El código de sede es obligatorio.");
        return $"convitec.cola.{codigoSede.Trim().ToUpperInvariant()}";
    }
}

public static class TiposMensaje
{
    public const string SyncInventario = "SYNC_INVENTARIO";
    public const string SolicitarSnapshot = "SOLICITAR_SNAPSHOT";
    public const string ReservarStock = "RESERVAR_STOCK";
    public const string RespuestaReserva = "RESPUESTA_RESERVA";
    public const string ConfirmarReserva = "CONFIRMAR_RESERVA";
    public const string LiberarReserva = "LIBERAR_RESERVA";
}

public class SobreMensaje
{
    public string IdMensaje { get; set; } = Guid.NewGuid().ToString("N");
    public string IdCorrelacion { get; set; } = "";
    public string Tipo { get; set; } = "";
    public string SedeOrigen { get; set; } = "";
    public string SedeDestino { get; set; } = "";
    public string FechaUtc { get; set; } = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
    public string Contenido { get; set; } = "";

    public string AJson()
    {
        var sb = new StringBuilder(256);
        sb.Append('{');
        EscribirCampo(sb, "idMensaje", IdMensaje, true);
        EscribirCampo(sb, "idCorrelacion", IdCorrelacion, false);
        EscribirCampo(sb, "tipo", Tipo, false);
        EscribirCampo(sb, "sedeOrigen", SedeOrigen, false);
        EscribirCampo(sb, "sedeDestino", SedeDestino, false);
        EscribirCampo(sb, "fechaUtc", FechaUtc, false);
        EscribirCampo(sb, "contenido", Contenido, false);
        sb.Append('}');
        return sb.ToString();
    }

    public static bool IntentarDesdeJson(string json, out SobreMensaje sobre)
    {
        sobre = new SobreMensaje { IdMensaje = "", FechaUtc = "" };
        if (string.IsNullOrWhiteSpace(json)) return false;

        int i = 0, n = json.Length;
        SaltarEspacios(json, ref i);
        if (i >= n || json[i] != '{') return false;
        i++;

        bool leyoAlguno = false;
        while (i < n)
        {
            SaltarEspacios(json, ref i);
            if (i < n && json[i] == '}') { i++; break; }

            if (!IntentarLeerCadena(json, ref i, out string clave)) return false;
            SaltarEspacios(json, ref i);
            if (i >= n || json[i] != ':') return false;
            i++;

            SaltarEspacios(json, ref i);
            if (!IntentarLeerCadena(json, ref i, out string valor)) return false;
            leyoAlguno = true;

            switch (clave)
            {
                case "idMensaje": sobre.IdMensaje = valor; break;
                case "idCorrelacion": sobre.IdCorrelacion = valor; break;
                case "tipo": sobre.Tipo = valor; break;
                case "sedeOrigen": sobre.SedeOrigen = valor; break;
                case "sedeDestino": sobre.SedeDestino = valor; break;
                case "fechaUtc": sobre.FechaUtc = valor; break;
                case "contenido": sobre.Contenido = valor; break;
            }

            SaltarEspacios(json, ref i);
            if (i < n && json[i] == ',') { i++; continue; }
            if (i < n && json[i] == '}') { i++; break; }
            return false;
        }

        return leyoAlguno && !string.IsNullOrWhiteSpace(sobre.Tipo);
    }

    private static void EscribirCampo(StringBuilder sb, string clave, string? valor, bool primero)
    {
        if (!primero) sb.Append(',');
        sb.Append('"').Append(clave).Append("\":\"");
        Escapar(sb, valor ?? "");
        sb.Append('"');
    }

    private static void Escapar(StringBuilder sb, string texto)
    {
        for (int i = 0; i < texto.Length; i++)
        {
            char c = texto[i];
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
    }

    private static void SaltarEspacios(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
    }

    private static bool IntentarLeerCadena(string s, ref int i, out string resultado)
    {
        resultado = "";
        if (i >= s.Length || s[i] != '"') return false;
        i++;

        var sb = new StringBuilder();
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"')
            {
                resultado = sb.ToString();
                return true;
            }
            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }
            if (i >= s.Length) return false;
            char esc = s[i++];
            switch (esc)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '/': sb.Append('/'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                    if (i + 4 > s.Length) return false;
                    if (!int.TryParse(s.Substring(i, 4), System.Globalization.NumberStyles.HexNumber, null, out int code))
                        return false;
                    sb.Append((char)code);
                    i += 4;
                    break;
                default:
                    return false;
            }
        }
        return false;
    }
}

public sealed class GestorConexionRabbitMQ : IDisposable
{
    private const byte FrameMethod = 1;
    private const byte FrameHeader = 2;
    private const byte FrameBody = 3;
    private const byte FrameHeartbeat = 8;
    private const byte FrameEnd = 0xCE;

    private const ushort CanalControl = 1;
    private const ushort CanalPublicacion = 2;

    private readonly SedeConfig _config;
    private readonly object _escrituraLock = new();

    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private Thread? _hiloLector;
    private volatile bool _conectado;
    private volatile bool _cerrando;
    private int _maxTamanoCuerpo = 131064;

    public GestorConexionRabbitMQ(SedeConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    public bool EstaConectado => _conectado;
    public string UltimoError { get; private set; } = "";
    public string ColaLocal => TopologiaRabbit.ColaDeSede(_config.CodigoSede);

    public event Action<SobreMensaje>? AlRecibirMensaje;

    public bool IntentarConectar(int timeoutMs = 3000)
    {
        Desconectar();
        _cerrando = false;

        try
        {
            var cliente = new TcpClient();
            var tareaConexion = cliente.ConnectAsync(_config.RabbitHost, _config.RabbitPuerto);
            if (!tareaConexion.Wait(timeoutMs < 250 ? 250 : timeoutMs) || !cliente.Connected)
            {
                cliente.Close();
                UltimoError = $"Tiempo agotado conectando a RabbitMQ ({_config.RabbitHost}:{_config.RabbitPuerto}).";
                return false;
            }

            cliente.NoDelay = true;
            var stream = cliente.GetStream();
            stream.ReadTimeout = Timeout.Infinite;
            stream.WriteTimeout = 5000;

            _tcp = cliente;
            _stream = stream;

            NegociarConexionAmqp(stream);
            AbrirCanal(stream, CanalControl);
            AbrirCanal(stream, CanalPublicacion);
            DeclararTopologiaCompleta(stream);
            IniciarConsumoColaLocal(stream);

            _conectado = true;
            UltimoError = "";

            _hiloLector = new Thread(BucleLectura)
            {
                IsBackground = true,
                Name = $"RabbitMQ-{_config.CodigoSede}"
            };
            _hiloLector.Start();
            return true;
        }
        catch (Exception ex)
        {
            UltimoError = ex.Message;
            CerrarRecursosInternos();
            return false;
        }
    }

    public bool PublicarFanout(SobreMensaje sobre)
    {
        if (sobre == null) throw new ArgumentNullException(nameof(sobre));
        sobre.SedeDestino = "";
        return PublicarInterno(TopologiaRabbit.ExchangeInventario, "", sobre);
    }

    public bool PublicarASede(string sedeDestino, SobreMensaje sobre)
    {
        if (sobre == null) throw new ArgumentNullException(nameof(sobre));
        if (string.IsNullOrWhiteSpace(sedeDestino))
            throw new ArgumentException("La sede destino es obligatoria.");

        string destino = sedeDestino.Trim().ToUpperInvariant();
        sobre.SedeDestino = destino;
        return PublicarInterno(TopologiaRabbit.ExchangeDirectoSedes, destino, sobre);
    }

    public void Desconectar()
    {
        _cerrando = true;
        if (_conectado && _stream != null)
        {
            try
            {
                lock (_escrituraLock)
                {
                    using var ms = new MemoryStream(32);
                    EscribirUInt16(ms, 10);
                    EscribirUInt16(ms, 50); // Connection.Close
                    EscribirUInt16(ms, 200);
                    EscribirShortStr(ms, "OK");
                    EscribirUInt16(ms, 0);
                    EscribirUInt16(ms, 0);
                    EnviarFrameSinLock(_stream, FrameMethod, 0, ms.ToArray());
                }
            }
            catch { }
        }
        CerrarRecursosInternos();
    }

    public void Dispose() => Desconectar();

    private bool PublicarInterno(string exchange, string routingKey, SobreMensaje sobre)
    {
        var stream = _stream;
        if (!_conectado || stream == null) return false;

        if (string.IsNullOrWhiteSpace(sobre.SedeOrigen))
            sobre.SedeOrigen = _config.CodigoSede;
        if (string.IsNullOrWhiteSpace(sobre.IdMensaje))
            sobre.IdMensaje = Guid.NewGuid().ToString("N");
        if (string.IsNullOrWhiteSpace(sobre.FechaUtc))
            sobre.FechaUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");

        byte[] cuerpo = Encoding.UTF8.GetBytes(sobre.AJson());

        try
        {
            lock (_escrituraLock)
            {
                using (var msMetodo = new MemoryStream(64))
                {
                    EscribirUInt16(msMetodo, 60);
                    EscribirUInt16(msMetodo, 40); // Basic.Publish
                    EscribirUInt16(msMetodo, 0);
                    EscribirShortStr(msMetodo, exchange);
                    EscribirShortStr(msMetodo, routingKey);
                    msMetodo.WriteByte(0);
                    EnviarFrameSinLock(stream, FrameMethod, CanalPublicacion, msMetodo.ToArray());
                }

                using (var msHeader = new MemoryStream(32))
                {
                    EscribirUInt16(msHeader, 60);
                    EscribirUInt16(msHeader, 0);
                    EscribirUInt64(msHeader, (ulong)cuerpo.Length);
                    EscribirUInt16(msHeader, 0x8000); // content-type presente
                    EscribirShortStr(msHeader, "application/json");
                    EnviarFrameSinLock(stream, FrameHeader, CanalPublicacion, msHeader.ToArray());
                }

                int offset = 0;
                while (offset < cuerpo.Length)
                {
                    int tam = Math.Min(_maxTamanoCuerpo, cuerpo.Length - offset);
                    EnviarFrameTrozoSinLock(stream, FrameBody, CanalPublicacion, cuerpo, offset, tam);
                    offset += tam;
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            UltimoError = ex.Message;
            CerrarRecursosInternos();
            return false;
        }
    }

    private void NegociarConexionAmqp(NetworkStream stream)
    {
        byte[] cabeceraProtocolo = { (byte)'A', (byte)'M', (byte)'Q', (byte)'P', 0, 0, 9, 1 };
        stream.Write(cabeceraProtocolo, 0, cabeceraProtocolo.Length);
        stream.Flush();

        EsperarMetodo(stream, 0, 10, 10); // Connection.Start

        using (var ms = new MemoryStream(128))
        {
            EscribirUInt16(ms, 10);
            EscribirUInt16(ms, 11); // Connection.StartOk
            EscribirUInt32(ms, 0);  // client-properties vacías
            EscribirShortStr(ms, "PLAIN");
            byte[] credenciales = Encoding.UTF8.GetBytes($"\0{_config.RabbitUsuario}\0{_config.RabbitClave}");
            EscribirUInt32(ms, (uint)credenciales.Length);
            ms.Write(credenciales, 0, credenciales.Length);
            EscribirShortStr(ms, "en_US");
            EnviarFrameSinLock(stream, FrameMethod, 0, ms.ToArray());
        }

        byte[] tune = EsperarMetodo(stream, 0, 10, 30); // Connection.Tune
        ushort srvCanales = LeerUInt16(tune, 4);
        uint srvFrameMax = LeerUInt32(tune, 6);
        ushort srvHeartbeat = LeerUInt16(tune, 10);

        ushort canalesNegociados = srvCanales == 0 ? (ushort)8 : Math.Min(srvCanales, (ushort)8);
        uint frameMaxNegociado = srvFrameMax == 0 ? 131072u : Math.Min(srvFrameMax, 131072u);
        if (frameMaxNegociado < 4096u) frameMaxNegociado = srvFrameMax;
        ushort heartbeatNegociado = srvHeartbeat == 0 ? (ushort)30 : Math.Min(srvHeartbeat, (ushort)30);

        _maxTamanoCuerpo = (int)frameMaxNegociado - 8;

        using (var ms = new MemoryStream(32))
        {
            EscribirUInt16(ms, 10);
            EscribirUInt16(ms, 31); // Connection.TuneOk
            EscribirUInt16(ms, canalesNegociados);
            EscribirUInt32(ms, frameMaxNegociado);
            EscribirUInt16(ms, heartbeatNegociado);
            EnviarFrameSinLock(stream, FrameMethod, 0, ms.ToArray());
        }

        using (var ms = new MemoryStream(32))
        {
            EscribirUInt16(ms, 10);
            EscribirUInt16(ms, 40); // Connection.Open
            EscribirShortStr(ms, "/");
            EscribirShortStr(ms, "");
            ms.WriteByte(0);
            EnviarFrameSinLock(stream, FrameMethod, 0, ms.ToArray());
        }

        EsperarMetodo(stream, 0, 10, 41); // Connection.OpenOk
    }

    private void AbrirCanal(NetworkStream stream, ushort canal)
    {
        using var ms = new MemoryStream(16);
        EscribirUInt16(ms, 20);
        EscribirUInt16(ms, 10); // Channel.Open
        EscribirShortStr(ms, "");
        EnviarFrameSinLock(stream, FrameMethod, canal, ms.ToArray());
        EsperarMetodo(stream, canal, 20, 11); // Channel.OpenOk
    }

    private void DeclararTopologiaCompleta(NetworkStream stream)
    {
        DeclararExchange(stream, TopologiaRabbit.ExchangeInventario, "fanout");
        DeclararExchange(stream, TopologiaRabbit.ExchangeDirectoSedes, "direct");

        string[] sedes = TopologiaRabbit.ObtenerCodigosSedes();
        for (int i = 0; i < sedes.Length; i++)
        {
            string codigo = sedes[i];
            string cola = TopologiaRabbit.ColaDeSede(codigo);
            DeclararCola(stream, cola);
            EnlazarCola(stream, cola, TopologiaRabbit.ExchangeInventario, "");
            EnlazarCola(stream, cola, TopologiaRabbit.ExchangeDirectoSedes, codigo);
        }
    }

    private void DeclararExchange(NetworkStream stream, string nombre, string tipo)
    {
        using var ms = new MemoryStream(64);
        EscribirUInt16(ms, 40);
        EscribirUInt16(ms, 10); // Exchange.Declare
        EscribirUInt16(ms, 0);
        EscribirShortStr(ms, nombre);
        EscribirShortStr(ms, tipo);
        ms.WriteByte(0x02);     // durable = true
        EscribirUInt32(ms, 0);  // arguments vacíos
        EnviarFrameSinLock(stream, FrameMethod, CanalControl, ms.ToArray());
        EsperarMetodo(stream, CanalControl, 40, 11);
    }

    private void DeclararCola(NetworkStream stream, string cola)
    {
        using var ms = new MemoryStream(64);
        EscribirUInt16(ms, 50);
        EscribirUInt16(ms, 10); // Queue.Declare
        EscribirUInt16(ms, 0);
        EscribirShortStr(ms, cola);
        ms.WriteByte(0x02);     // durable = true
        EscribirUInt32(ms, 0);  // arguments vacíos
        EnviarFrameSinLock(stream, FrameMethod, CanalControl, ms.ToArray());
        EsperarMetodo(stream, CanalControl, 50, 11);
    }

    private void EnlazarCola(NetworkStream stream, string cola, string exchange, string routingKey)
    {
        using var ms = new MemoryStream(96);
        EscribirUInt16(ms, 50);
        EscribirUInt16(ms, 20); // Queue.Bind
        EscribirUInt16(ms, 0);
        EscribirShortStr(ms, cola);
        EscribirShortStr(ms, exchange);
        EscribirShortStr(ms, routingKey);
        ms.WriteByte(0);
        EscribirUInt32(ms, 0);
        EnviarFrameSinLock(stream, FrameMethod, CanalControl, ms.ToArray());
        EsperarMetodo(stream, CanalControl, 50, 21);
    }

    private void IniciarConsumoColaLocal(NetworkStream stream)
    {
        using var ms = new MemoryStream(64);
        EscribirUInt16(ms, 60);
        EscribirUInt16(ms, 20); // Basic.Consume
        EscribirUInt16(ms, 0);
        EscribirShortStr(ms, ColaLocal);
        EscribirShortStr(ms, $"ctag-{_config.CodigoSede}-{Guid.NewGuid().ToString("N").Substring(0, 6)}");
        ms.WriteByte(0x00);     // autoAck = false (enviamos Basic.Ack explícito)
        EscribirUInt32(ms, 0);
        EnviarFrameSinLock(stream, FrameMethod, CanalControl, ms.ToArray());
        EsperarMetodo(stream, CanalControl, 60, 21);
    }

    private void BucleLectura()
    {
        var stream = _stream;
        if (stream == null) return;

        try
        {
            while (!_cerrando && _conectado)
            {
                LeerFrame(stream, out byte tipo, out ushort canal, out byte[] payload);

                if (tipo == FrameHeartbeat)
                {
                    ResponderHeartbeat(stream);
                    continue;
                }

                if (tipo != FrameMethod || payload.Length < 4) continue;

                ushort clase = LeerUInt16(payload, 0);
                ushort metodo = LeerUInt16(payload, 2);

                if (clase == 10 && metodo == 50) // Connection.Close del broker
                {
                    ResponderCloseOk(stream);
                    break;
                }

                if (clase == 60 && metodo == 60 && canal == CanalControl) // Basic.Deliver
                {
                    ProcesarEntrega(stream, payload);
                }
            }
        }
        catch (Exception ex)
        {
            if (!_cerrando) UltimoError = ex.Message;
        }
        finally
        {
            CerrarRecursosInternos();
        }
    }

    private void ProcesarEntrega(NetworkStream stream, byte[] deliverPayload)
    {
        int pos = 4;
        int lenTag = deliverPayload[pos];
        pos += 1 + lenTag;
        ulong deliveryTag = LeerUInt64(deliverPayload, pos);

        byte[] headerPayload = LeerSiguienteNoHeartbeat(stream, FrameHeader);
        ulong tamanoCuerpo = LeerUInt64(headerPayload, 4);

        byte[] cuerpo = new byte[(int)tamanoCuerpo];
        int copiados = 0;
        while (copiados < cuerpo.Length)
        {
            byte[] trozo = LeerSiguienteNoHeartbeat(stream, FrameBody);
            Buffer.BlockCopy(trozo, 0, cuerpo, copiados, trozo.Length);
            copiados += trozo.Length;
        }

        EnviarAck(stream, deliveryTag);

        string json = Encoding.UTF8.GetString(cuerpo);
        if (SobreMensaje.IntentarDesdeJson(json, out SobreMensaje sobre))
        {
            var manejador = AlRecibirMensaje;
            if (manejador != null)
            {
                try { manejador(sobre); }
                catch { }
            }
        }
    }

    private byte[] LeerSiguienteNoHeartbeat(NetworkStream stream, byte tipoEsperado)
    {
        while (true)
        {
            LeerFrame(stream, out byte tipo, out _, out byte[] payload);
            if (tipo == FrameHeartbeat)
            {
                ResponderHeartbeat(stream);
                continue;
            }
            if (tipo != tipoEsperado)
                throw new IOException($"Frame AMQP inesperado: recibido {tipo}, esperado {tipoEsperado}.");
            return payload;
        }
    }

    private void EnviarAck(NetworkStream stream, ulong deliveryTag)
    {
        lock (_escrituraLock)
        {
            using var ms = new MemoryStream(16);
            EscribirUInt16(ms, 60);
            EscribirUInt16(ms, 80); // Basic.Ack
            EscribirUInt64(ms, deliveryTag);
            ms.WriteByte(0);
            EnviarFrameSinLock(stream, FrameMethod, CanalControl, ms.ToArray());
        }
    }

    private void ResponderHeartbeat(NetworkStream stream)
    {
        lock (_escrituraLock)
        {
            EnviarFrameSinLock(stream, FrameHeartbeat, 0, Array.Empty<byte>());
        }
    }

    private void ResponderCloseOk(NetworkStream stream)
    {
        try
        {
            lock (_escrituraLock)
            {
                using var ms = new MemoryStream(8);
                EscribirUInt16(ms, 10);
                EscribirUInt16(ms, 51); // Connection.CloseOk
                EnviarFrameSinLock(stream, FrameMethod, 0, ms.ToArray());
            }
        }
        catch { }
    }

    private byte[] EsperarMetodo(NetworkStream stream, ushort canalEsperado, ushort claseEsperada, ushort metodoEsperado)
    {
        while (true)
        {
            LeerFrame(stream, out byte tipo, out ushort canal, out byte[] payload);
            if (tipo == FrameHeartbeat)
            {
                ResponderHeartbeat(stream);
                continue;
            }
            if (tipo != FrameMethod || payload.Length < 4)
                throw new IOException($"Respuesta AMQP inválida durante inicialización (tipo {tipo}).");

            ushort clase = LeerUInt16(payload, 0);
            ushort metodo = LeerUInt16(payload, 2);

            if (clase == 10 && metodo == 50)
                throw new IOException("El broker RabbitMQ rechazó la conexión (verifique usuario/clave o permisos).");
            if (clase == 20 && metodo == 40)
                throw new IOException("El broker RabbitMQ cerró el canal al declarar la topología.");

            if (canal == canalEsperado && clase == claseEsperada && metodo == metodoEsperado)
                return payload;
        }
    }

    private static void EnviarFrameSinLock(NetworkStream stream, byte tipo, ushort canal, byte[] payload) =>
        EnviarFrameTrozoSinLock(stream, tipo, canal, payload, 0, payload.Length);

    private static void EnviarFrameTrozoSinLock(NetworkStream stream, byte tipo, ushort canal, byte[] buffer, int offset, int count)
    {
        byte[] cabecera = new byte[7];
        cabecera[0] = tipo;
        cabecera[1] = (byte)(canal >> 8);
        cabecera[2] = (byte)(canal & 0xFF);
        cabecera[3] = (byte)((uint)count >> 24);
        cabecera[4] = (byte)(((uint)count >> 16) & 0xFF);
        cabecera[5] = (byte)(((uint)count >> 8) & 0xFF);
        cabecera[6] = (byte)((uint)count & 0xFF);

        stream.Write(cabecera, 0, 7);
        if (count > 0) stream.Write(buffer, offset, count);
        stream.WriteByte(FrameEnd);
        stream.Flush();
    }

    private static void LeerFrame(NetworkStream stream, out byte tipo, out ushort canal, out byte[] payload)
    {
        byte[] cabecera = new byte[7];
        LeerExacto(stream, cabecera, 7);

        tipo = cabecera[0];
        canal = (ushort)((cabecera[1] << 8) | cabecera[2]);
        int tam = (int)(((uint)cabecera[3] << 24) | ((uint)cabecera[4] << 16) | ((uint)cabecera[5] << 8) | cabecera[6]);

        payload = tam > 0 ? new byte[tam] : Array.Empty<byte>();
        if (tam > 0) LeerExacto(stream, payload, tam);

        byte[] fin = new byte[1];
        LeerExacto(stream, fin, 1);
        if (fin[0] != FrameEnd)
            throw new IOException("Trama AMQP inválida (marcador de cierre incorrecto).");
    }

    private static void LeerExacto(NetworkStream stream, byte[] destino, int cantidad)
    {
        int total = 0;
        while (total < cantidad)
        {
            int n = stream.Read(destino, total, cantidad - total);
            if (n <= 0) throw new EndOfStreamException("Conexión cerrada por RabbitMQ.");
            total += n;
        }
    }

    private void CerrarRecursosInternos()
    {
        _conectado = false;
        try { _stream?.Close(); } catch { }
        try { _tcp?.Close(); } catch { }
        _stream = null;
        _tcp = null;
    }

    private static void EscribirShortStr(Stream s, string texto)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(texto ?? "");
        if (bytes.Length > 255) throw new ArgumentException("Cadena AMQP supera 255 bytes.");
        s.WriteByte((byte)bytes.Length);
        if (bytes.Length > 0) s.Write(bytes, 0, bytes.Length);
    }

    private static void EscribirUInt16(Stream s, ushort v)
    {
        s.WriteByte((byte)(v >> 8));
        s.WriteByte((byte)(v & 0xFF));
    }

    private static void EscribirUInt32(Stream s, uint v)
    {
        s.WriteByte((byte)(v >> 24));
        s.WriteByte((byte)((v >> 16) & 0xFF));
        s.WriteByte((byte)((v >> 8) & 0xFF));
        s.WriteByte((byte)(v & 0xFF));
    }

    private static void EscribirUInt64(Stream s, ulong v)
    {
        for (int shift = 56; shift >= 0; shift -= 8)
            s.WriteByte((byte)((v >> shift) & 0xFF));
    }

    private static ushort LeerUInt16(byte[] b, int o) =>
        (ushort)((b[o] << 8) | b[o + 1]);

    private static uint LeerUInt32(byte[] b, int o) =>
        ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];

    private static ulong LeerUInt64(byte[] b, int o)
    {
        ulong r = 0;
        for (int i = 0; i < 8; i++) r = (r << 8) | b[o + i];
        return r;
    }
}
