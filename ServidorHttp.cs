using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ConviTEC;

public sealed class SolicitudHttp
{
    public string Metodo { get; set; } = "";
    public string Ruta { get; set; } = "";
    public string[] Segmentos { get; set; } = Array.Empty<string>();
    public string[] ClavesConsulta { get; set; } = Array.Empty<string>();
    public string[] ValoresConsulta { get; set; } = Array.Empty<string>();
    public string Cuerpo { get; set; } = "";

    public string Parametro(string nombre, string defecto = "")
    {
        for (int i = 0; i < ClavesConsulta.Length; i++)
            if (string.Equals(ClavesConsulta[i], nombre, StringComparison.OrdinalIgnoreCase))
                return ValoresConsulta[i];
        return defecto;
    }
}

public sealed class RespuestaHttp
{
    public int Codigo { get; set; } = 200;
    public string Json { get; set; } = "{}";

    public static RespuestaHttp Ok(string json) => new() { Codigo = 200, Json = json };
    public static RespuestaHttp Con(int codigo, string json) => new() { Codigo = codigo, Json = json };

    public static RespuestaHttp Error(int codigo, string mensaje, string codigoError = "")
    {
        string json = new JsonEscritor().AbrirObjeto()
            .Campo("error", mensaje)
            .Campo("codigo", codigoError.Length > 0 ? codigoError : codigo.ToString())
            .CerrarObjeto().ToString();
        return new RespuestaHttp { Codigo = codigo, Json = json };
    }
}

/// <summary>Servidor REST mínimo sobre HttpListener (sin frameworks web). El enrutamiento lo hace ApiSede.</summary>
public sealed class ServidorHttp : IDisposable
{
    private const int MaxCuerpoBytes = 1024 * 1024;

    private readonly int _puerto;
    private readonly Func<SolicitudHttp, Task<RespuestaHttp>> _manejador;
    private readonly Action<string> _log;
    private readonly bool _soloLocal;
    private HttpListener? _listener;
    private Thread? _hilo;
    private volatile bool _activo;

    public ServidorHttp(int puerto, Func<SolicitudHttp, Task<RespuestaHttp>> manejador, Action<string> log, bool soloLocal = false)
    {
        _puerto = puerto;
        _manejador = manejador;
        _log = log;
        _soloLocal = soloLocal;
    }

    public int Puerto => _puerto;
    public string PrefijoEscucha { get; private set; } = "";

    public bool Iniciar()
    {
        string[] prefijos = _soloLocal
            ? new[] { $"http://localhost:{_puerto}/" }
            : new[] { $"http://+:{_puerto}/", $"http://localhost:{_puerto}/" };

        for (int i = 0; i < prefijos.Length; i++)
        {
            var l = new HttpListener();
            l.Prefixes.Add(prefijos[i]);
            try
            {
                l.Start();
                _listener = l;
                PrefijoEscucha = prefijos[i];
                break;
            }
            catch (Exception ex)
            {
                try { l.Close(); } catch { }
                _log($"[HTTP] No se pudo escuchar en {prefijos[i]}: {ex.Message}");
            }
        }

        if (_listener == null) return false;

        _activo = true;
        _hilo = new Thread(BucleAceptar) { IsBackground = true, Name = $"HTTP-{_puerto}" };
        _hilo.Start();
        _log($"[HTTP] Escuchando en {PrefijoEscucha}");
        return true;
    }

    public void Detener()
    {
        _activo = false;
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
        _listener = null;
    }

    public void Dispose() => Detener();

    private void BucleAceptar()
    {
        while (_activo && _listener != null)
        {
            HttpListenerContext ctx;
            try { ctx = _listener.GetContext(); }
            catch { break; }

            _ = Task.Run(() => AtenderAsync(ctx));
        }
    }

    private async Task AtenderAsync(HttpListenerContext ctx)
    {
        DateTime inicio = DateTime.UtcNow;
        string metodo = ctx.Request.HttpMethod.ToUpperInvariant();
        string ruta = ctx.Request.Url?.AbsolutePath ?? "/";
        int codigo = 500;

        try
        {
            ctx.Response.Headers.Add("Access-Control-Allow-Origin", "*");
            ctx.Response.Headers.Add("Access-Control-Allow-Methods", "GET, POST, PUT, DELETE, OPTIONS");
            ctx.Response.Headers.Add("Access-Control-Allow-Headers", "Content-Type, Authorization");

            if (metodo == "OPTIONS")
            {
                codigo = 204;
                ctx.Response.StatusCode = 204;
                ctx.Response.Close();
                return;
            }

            if ((metodo == "GET" || metodo == "HEAD") && !ruta.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            {
                int? codigoEstatico = await IntentarServirEstaticoAsync(ctx, ruta, metodo == "HEAD");
                if (codigoEstatico.HasValue)
                {
                    codigo = codigoEstatico.Value;
                    return;
                }
            }

            RespuestaHttp respuesta;
            if (ctx.Request.ContentLength64 > MaxCuerpoBytes)
            {
                respuesta = RespuestaHttp.Error(413, "El cuerpo de la solicitud excede 1 MB.", "CUERPO_GRANDE");
            }
            else
            {
                string cuerpo = "";
                if (ctx.Request.HasEntityBody)
                {
                    using var lector = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    cuerpo = await lector.ReadToEndAsync();
                }

                SolicitudHttp sol = Construir(metodo, ruta, ctx.Request.Url?.Query ?? "", cuerpo);
                try
                {
                    respuesta = await _manejador(sol);
                }
                catch (Exception ex)
                {
                    _log($"[HTTP] Error no controlado en {metodo} {ruta}: {ex.Message}");
                    respuesta = RespuestaHttp.Error(500, "Error interno del servidor.", "ERROR_INTERNO");
                }
            }

            codigo = respuesta.Codigo;
            byte[] bytes = Encoding.UTF8.GetBytes(respuesta.Json);
            ctx.Response.StatusCode = respuesta.Codigo;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
            ctx.Response.Close();
        }
        catch (Exception ex)
        {
            _log($"[HTTP] Error respondiendo {metodo} {ruta}: {ex.Message}");
            try { ctx.Response.Abort(); } catch { }
        }
        finally
        {
            int ms = (int)(DateTime.UtcNow - inicio).TotalMilliseconds;
            _log($"[HTTP] {metodo} {ruta} -> {codigo} ({ms} ms)");
        }
    }

    private static SolicitudHttp Construir(string metodo, string ruta, string consulta, string cuerpo)
    {
        var claves = new ArregloDinamico<string>(4);
        var valores = new ArregloDinamico<string>(4);
        string q = consulta.StartsWith('?') ? consulta.Substring(1) : consulta;
        if (q.Length > 0)
        {
            string[] pares = q.Split('&', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < pares.Length; i++)
            {
                int eq = pares[i].IndexOf('=');
                string k = eq >= 0 ? pares[i].Substring(0, eq) : pares[i];
                string v = eq >= 0 ? pares[i].Substring(eq + 1) : "";
                claves.Agregar(Decodificar(k));
                valores.Agregar(Decodificar(v));
            }
        }

        string[] seg = ruta.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < seg.Length; i++) seg[i] = Decodificar(seg[i]);

        return new SolicitudHttp
        {
            Metodo = metodo,
            Ruta = ruta,
            Segmentos = seg,
            ClavesConsulta = claves.AArreglo(),
            ValoresConsulta = valores.AArreglo(),
            Cuerpo = cuerpo
        };
    }

    private static string Decodificar(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
        catch { return s; }
    }

    private static async Task<int?> IntentarServirEstaticoAsync(HttpListenerContext ctx, string ruta, bool soloCabeceras)
    {
        string? raizWeb = ResolverCarpetaWeb();
        if (raizWeb == null) return null;

        string relativa = ruta == "/" ? "index.html" : ruta.TrimStart('/');
        if (relativa.Length == 0) relativa = "index.html";
        if (relativa.Contains("..")) return null;

        string raizFull = Path.GetFullPath(raizWeb);
        string archivo = Path.GetFullPath(Path.Combine(raizFull, relativa.Replace('/', Path.DirectorySeparatorChar)));
        if (!archivo.StartsWith(raizFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(archivo, raizFull, StringComparison.OrdinalIgnoreCase))
            return null;

        if (!File.Exists(archivo)) return null;

        byte[] bytes = await File.ReadAllBytesAsync(archivo);
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = TipoContenido(archivo);
        ctx.Response.ContentLength64 = bytes.Length;
        if (!soloCabeceras)
            await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
        ctx.Response.Close();
        return 200;
    }

    private static string? ResolverCarpetaWeb()
    {
        string enActual = Path.Combine(Directory.GetCurrentDirectory(), "web");
        if (Directory.Exists(enActual)) return enActual;

        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 4 && !string.IsNullOrEmpty(dir); i++)
        {
            string candidato = Path.Combine(dir, "web");
            if (Directory.Exists(candidato)) return candidato;
            dir = Directory.GetParent(dir)?.FullName;
        }
        return null;
    }

    private static string TipoContenido(string ruta) => Path.GetExtension(ruta).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "application/javascript; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".ico" => "image/x-icon",
        _ => "application/octet-stream"
    };
}
