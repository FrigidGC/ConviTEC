using System;
using System.Globalization;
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
        Array.Copy(_sedes, copia, _sedes.Length);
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
        var sb = new StringBuilder(192 + (Contenido?.Length ?? 0));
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

        int inicio = i;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '"')
            {
                resultado = s.Substring(inicio, i - inicio);
                i++;
                return true;
            }
            if (c == '\\') break;
            i++;
        }

        if (i >= s.Length) return false;

        var sb = new StringBuilder(32);
        if (i > inicio) sb.Append(s, inicio, i - inicio);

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
                    if (!int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, null, out int code))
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

    private static readonly byte[] _cabeceraAmqp = { (byte)'A', (byte)'M', (byte)'Q', (byte)'P', 0, 0, 9, 1 };
    private static readonly byte[] _tramaHeartbeat = { FrameHeartbeat, 0, 0, 0, 0, 0, 0, FrameEnd };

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
        int espera = timeoutMs < 250 ? 250 : timeoutMs;

        try
        {
            var cliente = new TcpClient();
            using var cts = new CancellationTokenSource(espera);
            try
            {
                cliente.ConnectAsync(_config.RabbitHost, _config.RabbitPuerto, cts.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                cliente.Close();
                UltimoError = $"Tiempo agotado conectando a RabbitMQ ({_config.RabbitHost}:{_config.RabbitPuerto}).";
                return false;
            }
            if (!cliente.Connected)
            {
                cliente.Close();
                UltimoError = $"Tiempo agotado conectando a RabbitMQ ({_config.RabbitHost}:{_config.RabbitPuerto}).";
                return false;
            }

            cliente.NoDelay = true;
            var stream = cliente.GetStream();
            stream.ReadTimeout = espera;
            stream.WriteTimeout = 5000;

            _tcp = cliente;
            _stream = stream;

            byte[] scratch = new byte[8];
            NegociarConexionAmqp(stream, scratch);
            AbrirCanal(stream, CanalControl, scratch);
            AbrirCanal(stream, CanalPublicacion, scratch);
            DeclararTopologiaCompleta(stream, scratch);
            IniciarConsumoColaLocal(stream, scratch);

            stream.ReadTimeout = Timeout.Infinite;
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
                    EnviarMetodo(_stream, 0, 10, 50, ms =>
                    {
                        EscribirUInt16(ms, 200);
                        EscribirShortStr(ms, "OK");
                        EscribirUInt16(ms, 0);
                        EscribirUInt16(ms, 0);
                    });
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
            using var paquete = new MemoryStream(cuerpo.Length + 128);

            // 1. Basic.Publish (60, 40)
            EscribirFrameMetodoEnBuffer(paquete, CanalPublicacion, 60, 40, ms =>
            {
                EscribirUInt16(ms, 0);
                EscribirShortStr(ms, exchange);
                EscribirShortStr(ms, routingKey);
                ms.WriteByte(0);
            });

            // 2. Content Header
            using (var msHeader = new MemoryStream(32))
            {
                EscribirUInt16(msHeader, 60);
                EscribirUInt16(msHeader, 0);
                EscribirUInt64(msHeader, (ulong)cuerpo.Length);
                EscribirUInt16(msHeader, 0x8000);
                EscribirShortStr(msHeader, "application/json");
                EscribirFrameEnBuffer(paquete, FrameHeader, CanalPublicacion, msHeader.GetBuffer(), 0, (int)msHeader.Length);
            }

            // 3. Content Body (particionado según frameMax negociado)
            int offset = 0;
            while (offset < cuerpo.Length)
            {
                int tam = Math.Min(_maxTamanoCuerpo, cuerpo.Length - offset);
                EscribirFrameEnBuffer(paquete, FrameBody, CanalPublicacion, cuerpo, offset, tam);
                offset += tam;
            }

            lock (_escrituraLock)
            {
                stream.Write(paquete.GetBuffer(), 0, (int)paquete.Length);
                stream.Flush();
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

    private void NegociarConexionAmqp(NetworkStream stream, byte[] scratch)
    {
        stream.Write(_cabeceraAmqp, 0, _cabeceraAmqp.Length);
        stream.Flush();

        EsperarMetodo(stream, 0, 10, 10, scratch); // Connection.Start

        EnviarMetodo(stream, 0, 10, 11, ms =>
        {
            EscribirUInt32(ms, 0);
            EscribirShortStr(ms, "PLAIN");
            byte[] credenciales = Encoding.UTF8.GetBytes($"\0{_config.RabbitUsuario}\0{_config.RabbitClave}");
            EscribirUInt32(ms, (uint)credenciales.Length);
            ms.Write(credenciales, 0, credenciales.Length);
            EscribirShortStr(ms, "en_US");
        });

        byte[] tune = EsperarMetodo(stream, 0, 10, 30, scratch); // Connection.Tune
        ushort srvCanales = LeerUInt16(tune, 4);
        uint srvFrameMax = LeerUInt32(tune, 6);
        ushort srvHeartbeat = LeerUInt16(tune, 10);

        ushort canales = srvCanales == 0 ? (ushort)8 : Math.Min(srvCanales, (ushort)8);
        uint frameMax = srvFrameMax == 0 ? 131072u : Math.Min(srvFrameMax, 131072u);
        if (frameMax < 4096u) frameMax = srvFrameMax;
        ushort heartbeat = srvHeartbeat == 0 ? (ushort)30 : Math.Min(srvHeartbeat, (ushort)30);

        _maxTamanoCuerpo = (int)frameMax - 8;

        EnviarMetodo(stream, 0, 10, 31, ms =>
        {
            EscribirUInt16(ms, canales);
            EscribirUInt32(ms, frameMax);
            EscribirUInt16(ms, heartbeat);
        });

        EnviarMetodo(stream, 0, 10, 40, ms =>
        {
            EscribirShortStr(ms, "/");
            EscribirShortStr(ms, "");
            ms.WriteByte(0);
        });

        EsperarMetodo(stream, 0, 10, 41, scratch); // Connection.OpenOk
    }

    private void AbrirCanal(NetworkStream stream, ushort canal, byte[] scratch)
    {
        EnviarMetodo(stream, canal, 20, 10, ms => EscribirShortStr(ms, ""));
        EsperarMetodo(stream, canal, 20, 11, scratch);
    }

    private void DeclararTopologiaCompleta(NetworkStream stream, byte[] scratch)
    {
        DeclararExchange(stream, TopologiaRabbit.ExchangeInventario, "fanout", scratch);
        DeclararExchange(stream, TopologiaRabbit.ExchangeDirectoSedes, "direct", scratch);

        string[] sedes = TopologiaRabbit.ObtenerCodigosSedes();
        for (int i = 0; i < sedes.Length; i++)
        {
            string codigo = sedes[i];
            string cola = TopologiaRabbit.ColaDeSede(codigo);
            DeclararCola(stream, cola, scratch);
            EnlazarCola(stream, cola, TopologiaRabbit.ExchangeInventario, "", scratch);
            EnlazarCola(stream, cola, TopologiaRabbit.ExchangeDirectoSedes, codigo, scratch);
        }
    }

    private void DeclararExchange(NetworkStream stream, string nombre, string tipo, byte[] scratch)
    {
        EnviarMetodo(stream, CanalControl, 40, 10, ms =>
        {
            EscribirUInt16(ms, 0);
            EscribirShortStr(ms, nombre);
            EscribirShortStr(ms, tipo);
            ms.WriteByte(0x02);
            EscribirUInt32(ms, 0);
        });
        EsperarMetodo(stream, CanalControl, 40, 11, scratch);
    }

    private void DeclararCola(NetworkStream stream, string cola, byte[] scratch)
    {
        EnviarMetodo(stream, CanalControl, 50, 10, ms =>
        {
            EscribirUInt16(ms, 0);
            EscribirShortStr(ms, cola);
            ms.WriteByte(0x02);
            EscribirUInt32(ms, 0);
        });
        EsperarMetodo(stream, CanalControl, 50, 11, scratch);
    }

    private void EnlazarCola(NetworkStream stream, string cola, string exchange, string routingKey, byte[] scratch)
    {
        EnviarMetodo(stream, CanalControl, 50, 20, ms =>
        {
            EscribirUInt16(ms, 0);
            EscribirShortStr(ms, cola);
            EscribirShortStr(ms, exchange);
            EscribirShortStr(ms, routingKey);
            ms.WriteByte(0);
            EscribirUInt32(ms, 0);
        });
        EsperarMetodo(stream, CanalControl, 50, 21, scratch);
    }

    private void IniciarConsumoColaLocal(NetworkStream stream, byte[] scratch)
    {
        EnviarMetodo(stream, CanalControl, 60, 20, ms =>
        {
            EscribirUInt16(ms, 0);
            EscribirShortStr(ms, ColaLocal);
            EscribirShortStr(ms, $"ctag-{_config.CodigoSede}-{Guid.NewGuid().ToString("N").Substring(0, 6)}");
            ms.WriteByte(0);
            EscribirUInt32(ms, 0);
        });
        EsperarMetodo(stream, CanalControl, 60, 21, scratch);
    }

    private void BucleLectura()
    {
        var stream = _stream;
        if (stream == null) return;

        byte[] scratch = new byte[8];
        try
        {
            while (!_cerrando && _conectado)
            {
                LeerFrame(stream, scratch, out byte tipo, out ushort canal, out byte[] payload);

                if (tipo == FrameHeartbeat)
                {
                    ResponderHeartbeat(stream);
                    continue;
                }

                if (tipo != FrameMethod || payload.Length < 4) continue;

                ushort clase = LeerUInt16(payload, 0);
                ushort metodo = LeerUInt16(payload, 2);

                if (clase == 10 && metodo == 50)
                {
                    ResponderCloseOk(stream);
                    break;
                }

                if (clase == 60 && metodo == 60 && canal == CanalControl)
                {
                    ProcesarEntrega(stream, scratch, payload);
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

    private void ProcesarEntrega(NetworkStream stream, byte[] scratch, byte[] deliverPayload)
    {
        int pos = 4;
        pos += 1 + deliverPayload[pos];
        ulong deliveryTag = LeerUInt64(deliverPayload, pos);

        byte[] headerPayload = LeerSiguienteNoHeartbeat(stream, scratch, FrameHeader);
        ulong tamanoCuerpo = LeerUInt64(headerPayload, 4);

        byte[] cuerpo = tamanoCuerpo > 0 ? new byte[(int)tamanoCuerpo] : Array.Empty<byte>();
        int copiados = 0;
        while (copiados < cuerpo.Length)
        {
            byte[] trozo = LeerSiguienteNoHeartbeat(stream, scratch, FrameBody);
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

    private byte[] LeerSiguienteNoHeartbeat(NetworkStream stream, byte[] scratch, byte tipoEsperado)
    {
        while (true)
        {
            LeerFrame(stream, scratch, out byte tipo, out _, out byte[] payload);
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
            EnviarMetodo(stream, CanalControl, 60, 80, ms =>
            {
                EscribirUInt64(ms, deliveryTag);
                ms.WriteByte(0);
            });
        }
    }

    private void ResponderHeartbeat(NetworkStream stream)
    {
        lock (_escrituraLock)
        {
            stream.Write(_tramaHeartbeat, 0, _tramaHeartbeat.Length);
            stream.Flush();
        }
    }

    private void ResponderCloseOk(NetworkStream stream)
    {
        try
        {
            lock (_escrituraLock) EnviarMetodo(stream, 0, 10, 51);
        }
        catch { }
    }

    private byte[] EsperarMetodo(NetworkStream stream, ushort canalEsperado, ushort claseEsperada, ushort metodoEsperado, byte[] scratch)
    {
        while (true)
        {
            LeerFrame(stream, scratch, out byte tipo, out ushort canal, out byte[] payload);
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

    private static void EnviarMetodo(NetworkStream stream, ushort canal, ushort clase, ushort metodo, Action<MemoryStream>? escribirArgs = null)
    {
        using var paquete = new MemoryStream(112);
        EscribirFrameMetodoEnBuffer(paquete, canal, clase, metodo, escribirArgs);
        stream.Write(paquete.GetBuffer(), 0, (int)paquete.Length);
        stream.Flush();
    }

    private static void EscribirFrameMetodoEnBuffer(MemoryStream destino, ushort canal, ushort clase, ushort metodo, Action<MemoryStream>? escribirArgs)
    {
        using var ms = new MemoryStream(96);
        EscribirUInt16(ms, clase);
        EscribirUInt16(ms, metodo);
        escribirArgs?.Invoke(ms);
        EscribirFrameEnBuffer(destino, FrameMethod, canal, ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static void EscribirFrameEnBuffer(Stream destino, byte tipo, ushort canal, byte[] buffer, int offset, int count)
    {
        destino.WriteByte(tipo);
        EscribirUInt16(destino, canal);
        EscribirUInt32(destino, (uint)count);
        if (count > 0) destino.Write(buffer, offset, count);
        destino.WriteByte(FrameEnd);
    }

    private static void LeerFrame(NetworkStream stream, byte[] scratch, out byte tipo, out ushort canal, out byte[] payload)
    {
        LeerExacto(stream, scratch, 7);

        tipo = scratch[0];
        canal = LeerUInt16(scratch, 1);
        int tam = (int)LeerUInt32(scratch, 3);

        payload = tam > 0 ? new byte[tam] : Array.Empty<byte>();
        if (tam > 0) LeerExacto(stream, payload, tam);

        LeerExacto(stream, scratch, 1);
        if (scratch[0] != FrameEnd)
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
