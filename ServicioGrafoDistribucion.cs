using System;
using System.IO;
using System.Text;

namespace ConviTEC;

public class ResultadoRuta
{
    public bool ExisteRuta { get; set; }
    public string Origen { get; set; } = "";
    public string Destino { get; set; } = "";
    public int TiempoTotalMin { get; set; }
    public string[] RecorridoUbicaciones { get; set; } = Array.Empty<string>();
    public string[] CodigosRutas { get; set; } = Array.Empty<string>();
    public string Mensaje { get; set; } = "";
}

public class ResultadoValidacionAlcanzabilidad
{
    public bool EsTotalmenteConexo { get; set; }
    public int CantidadVertices { get; set; }
    public int CantidadRutas { get; set; }
    public int CantidadComponentes { get; set; }
    public string[][] ComponentesConexas { get; set; } = Array.Empty<string[]>();
    public string Resumen { get; set; } = "";
}

public class ServicioGrafoDistribucion
{
    private readonly GrafoMatrizAdyacencia _grafo;
    private Ruta[] _rutas;

    public GrafoMatrizAdyacencia Grafo => _grafo;
    public Ruta[] Rutas => _rutas;

    public ServicioGrafoDistribucion(int capacidadInicial = 16)
    {
        _grafo = new GrafoMatrizAdyacencia(capacidadInicial);
        _rutas = Array.Empty<Ruta>();
    }

    public static ServicioGrafoDistribucion CargarDesdeArchivo(string rutaArchivoJson)
    {
        var servicio = new ServicioGrafoDistribucion();
        servicio.CargarRutasDesdeArchivo(rutaArchivoJson);
        return servicio;
    }

    public void CargarRutasDesdeArchivo(string rutaArchivoJson)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivoJson))
            throw new ArgumentException("La ruta del archivo de rutas no puede estar vacía.");

        if (!File.Exists(rutaArchivoJson))
            throw new FileNotFoundException($"No se encontró el archivo de rutas en: {rutaArchivoJson}");

        string json = File.ReadAllText(rutaArchivoJson, Encoding.UTF8);
        CargarRutasDesdeJson(json);
    }

    public void CargarRutasDesdeJson(string json)
    {
        _grafo.Limpiar();
        _rutas = ParsearRutasJson(json);

        for (int i = 0; i < _rutas.Length; i++)
        {
            if (_rutas[i] != null)
            {
                _grafo.AgregarRuta(_rutas[i]);
            }
        }
    }

    public bool EsAlcanzable(string origen, string destino)
    {
        string o = ResolverUbicacion(origen);
        string d = ResolverUbicacion(destino);

        int u = _grafo.IndiceDe(o);
        int v = _grafo.IndiceDe(d);

        if (u < 0 || v < 0) return false;
        if (u == v) return true;

        int n = _grafo.CantidadVertices;
        bool[] visitado = new bool[n];
        var cola = new Cola<int>();

        visitado[u] = true;
        cola.Encolar(u);

        while (!cola.EstaVacia)
        {
            int actual = cola.Desencolar();
            if (actual == v) return true;

            for (int i = 0; i < n; i++)
            {
                if (!visitado[i] && _grafo.ExisteArista(actual, i))
                {
                    visitado[i] = true;
                    cola.Encolar(i);
                }
            }
        }

        return false;
    }

    public string[] ObtenerVerticesAlcanzables(string origen)
    {
        string o = ResolverUbicacion(origen);
        int u = _grafo.IndiceDe(o);
        if (u < 0) return Array.Empty<string>();

        int n = _grafo.CantidadVertices;
        bool[] visitado = new bool[n];
        var cola = new Cola<int>();
        var alcanzables = new ArregloDinamico<string>(n);

        visitado[u] = true;
        cola.Encolar(u);

        while (!cola.EstaVacia)
        {
            int actual = cola.Desencolar();
            alcanzables.Agregar(_grafo.ObtenerVertice(actual));

            for (int i = 0; i < n; i++)
            {
                if (!visitado[i] && _grafo.ExisteArista(actual, i))
                {
                    visitado[i] = true;
                    cola.Encolar(i);
                }
            }
        }

        return alcanzables.AArreglo();
    }

    public ResultadoValidacionAlcanzabilidad ValidarAlcanzabilidadGrafo()
    {
        int n = _grafo.CantidadVertices;
        if (n == 0)
        {
            return new ResultadoValidacionAlcanzabilidad
            {
                EsTotalmenteConexo = false,
                CantidadVertices = 0,
                CantidadRutas = 0,
                CantidadComponentes = 0,
                Resumen = "El grafo no contiene ubicaciones registradas."
            };
        }

        bool[] visitado = new bool[n];
        var componentes = new ArregloDinamico<string[]>();

        for (int i = 0; i < n; i++)
        {
            if (visitado[i]) continue;

            var comp = new ArregloDinamico<string>();
            var cola = new Cola<int>();

            visitado[i] = true;
            cola.Encolar(i);

            while (!cola.EstaVacia)
            {
                int actual = cola.Desencolar();
                comp.Agregar(_grafo.ObtenerVertice(actual));

                for (int j = 0; j < n; j++)
                {
                    if (!visitado[j] && _grafo.ExisteArista(actual, j))
                    {
                        visitado[j] = true;
                        cola.Encolar(j);
                    }
                }
            }

            componentes.Agregar(comp.AArreglo());
        }

        bool conexo = componentes.Cantidad == 1;
        var sb = new StringBuilder();
        sb.Append($"Grafo con {n} ubicaciones y {_grafo.CantidadAristas} conexiones. ");
        sb.Append(conexo
            ? "Grafo totalmente conexo: todas las ubicaciones son alcanzables entre sí."
            : $"Grafo dividido en {componentes.Cantidad} componentes conexas independientes (existen ubicaciones aisladas o desconectadas).");

        return new ResultadoValidacionAlcanzabilidad
        {
            EsTotalmenteConexo = conexo,
            CantidadVertices = n,
            CantidadRutas = _grafo.CantidadAristas,
            CantidadComponentes = componentes.Cantidad,
            ComponentesConexas = componentes.AArreglo(),
            Resumen = sb.ToString()
        };
    }

    public ResultadoRuta CalcularRutaMasCorta(string origen, string destino)
    {
        string o = ResolverUbicacion(origen);
        string d = ResolverUbicacion(destino);

        int u = _grafo.IndiceDe(o);
        int v = _grafo.IndiceDe(d);

        if (u < 0)
        {
            return new ResultadoRuta
            {
                ExisteRuta = false,
                Origen = origen,
                Destino = destino,
                Mensaje = $"Ubicación de origen '{origen}' no existe en el grafo."
            };
        }

        if (v < 0)
        {
            return new ResultadoRuta
            {
                ExisteRuta = false,
                Origen = origen,
                Destino = destino,
                Mensaje = $"Ubicación de destino '{destino}' no existe en el grafo."
            };
        }

        if (u == v)
        {
            return new ResultadoRuta
            {
                ExisteRuta = true,
                Origen = o,
                Destino = d,
                TiempoTotalMin = 0,
                RecorridoUbicaciones = new[] { o },
                CodigosRutas = Array.Empty<string>(),
                Mensaje = "Origen y destino son la misma ubicación."
            };
        }

        int n = _grafo.CantidadVertices;
        int[] dist = new int[n];
        bool[] visitado = new bool[n];
        int[] previo = new int[n];

        for (int i = 0; i < n; i++)
        {
            dist[i] = GrafoMatrizAdyacencia.Infinito;
            visitado[i] = false;
            previo[i] = -1;
        }

        dist[u] = 0;

        for (int paso = 0; paso < n - 1; paso++)
        {
            int minVal = GrafoMatrizAdyacencia.Infinito;
            int minIdx = -1;

            for (int i = 0; i < n; i++)
            {
                if (!visitado[i] && dist[i] < minVal)
                {
                    minVal = dist[i];
                    minIdx = i;
                }
            }

            if (minIdx == -1 || minIdx == v) break;
            visitado[minIdx] = true;

            for (int j = 0; j < n; j++)
            {
                if (!visitado[j] && _grafo.ExisteArista(minIdx, j))
                {
                    int peso = _grafo.ObtenerPeso(minIdx, j);
                    if (dist[minIdx] + peso < dist[j])
                    {
                        dist[j] = dist[minIdx] + peso;
                        previo[j] = minIdx;
                    }
                }
            }
        }

        if (dist[v] >= GrafoMatrizAdyacencia.Infinito)
        {
            return new ResultadoRuta
            {
                ExisteRuta = false,
                Origen = o,
                Destino = d,
                Mensaje = $"No existe ruta alcanzable entre '{o}' y '{d}'."
            };
        }

        var caminoPila = new ArregloDinamico<int>(n);
        for (int curr = v; curr != -1; curr = previo[curr])
        {
            caminoPila.Agregar(curr);
        }

        int cant = caminoPila.Cantidad;
        var recorrido = new string[cant];
        for (int i = 0; i < cant; i++)
        {
            recorrido[i] = _grafo.ObtenerVertice(caminoPila[cant - 1 - i]);
        }

        var codigos = new string[cant - 1];
        for (int i = 0; i < cant - 1; i++)
        {
            codigos[i] = _grafo.ObtenerCodigoRuta(recorrido[i], recorrido[i + 1]);
        }

        return new ResultadoRuta
        {
            ExisteRuta = true,
            Origen = o,
            Destino = d,
            TiempoTotalMin = dist[v],
            RecorridoUbicaciones = recorrido,
            CodigosRutas = codigos,
            Mensaje = $"Ruta óptima calculada: {dist[v]} minutos ({string.Join(" -> ", recorrido)})."
        };
    }

    public string ResolverUbicacion(string entrada)
    {
        if (string.IsNullOrWhiteSpace(entrada)) return "";
        string limpia = entrada.Trim();

        // Mapeo común por código de sede oficial
        switch (limpia.ToUpperInvariant())
        {
            case "LIB":
            case "LIBERIA":
            case "LIBERIA (SEDE)":
                return BuscarCoincidenciaVertice("Liberia");

            case "ALA":
            case "ALAJUELA":
            case "ALAJUELA (SEDE)":
                return BuscarCoincidenciaVertice("Alajuela");

            case "SJO":
            case "SAN JOSÉ":
            case "SAN JOSE":
            case "SAN JOSÉ (SEDE)":
            case "SAN JOSE (SEDE)":
                return BuscarCoincidenciaVertice("San José");

            case "LIM":
            case "LIMÓN":
            case "LIMON":
            case "LIMÓN (SEDE)":
            case "LIMON (SEDE)":
                return BuscarCoincidenciaVertice("Limón");
        }

        return BuscarCoincidenciaVertice(limpia);
    }

    private string BuscarCoincidenciaVertice(string nombre)
    {
        if (_grafo.ContieneVertice(nombre))
            return nombre;

        string[] vertices = _grafo.ObtenerVertices();
        for (int i = 0; i < vertices.Length; i++)
        {
            if (string.Equals(vertices[i], nombre, StringComparison.OrdinalIgnoreCase))
                return vertices[i];
        }

        for (int i = 0; i < vertices.Length; i++)
        {
            if (vertices[i].IndexOf(nombre, StringComparison.OrdinalIgnoreCase) >= 0 ||
                nombre.IndexOf(vertices[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return vertices[i];
            }
        }

        return nombre;
    }

    public static Ruta[] ParsearRutasJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Array.Empty<Ruta>();

        var lista = new ArregloDinamico<Ruta>();
        int i = 0, n = json.Length;
        SaltarEspacios(json, ref i);

        if (i >= n || json[i] != '[')
            throw new FormatException("El JSON de rutas debe iniciar con un arreglo '['.");

        i++;

        while (i < n)
        {
            SaltarEspacios(json, ref i);
            if (i < n && json[i] == ']')
            {
                i++;
                break;
            }

            if (json[i] == '{')
            {
                i++;
                var ruta = new Ruta();
                while (i < n)
                {
                    SaltarEspacios(json, ref i);
                    if (i < n && json[i] == '}')
                    {
                        i++;
                        break;
                    }

                    if (!IntentarLeerCadena(json, ref i, out string clave))
                        throw new FormatException($"Error al leer clave en posición {i}.");

                    SaltarEspacios(json, ref i);
                    if (i >= n || json[i] != ':')
                        throw new FormatException($"Se esperaba ':' tras clave '{clave}' en posición {i}.");
                    i++;

                    SaltarEspacios(json, ref i);
                    if (i < n && json[i] == '"')
                    {
                        if (!IntentarLeerCadena(json, ref i, out string valCadena))
                            throw new FormatException($"Error al leer valor para '{clave}'.");

                        if (string.Equals(clave, "codigo", StringComparison.OrdinalIgnoreCase))
                            ruta.Codigo = valCadena.Trim();
                        else if (string.Equals(clave, "origen", StringComparison.OrdinalIgnoreCase))
                            ruta.Origen = valCadena.Trim();
                        else if (string.Equals(clave, "destino", StringComparison.OrdinalIgnoreCase))
                            ruta.Destino = valCadena.Trim();
                    }
                    else
                    {
                        int inicioNum = i;
                        while (i < n && (char.IsDigit(json[i]) || json[i] == '-'))
                            i++;

                        string valNum = json.Substring(inicioNum, i - inicioNum).Trim();
                        if (int.TryParse(valNum, out int min))
                        {
                            if (string.Equals(clave, "tiempoMin", StringComparison.OrdinalIgnoreCase))
                                ruta.TiempoMin = min;
                        }
                    }

                    SaltarEspacios(json, ref i);
                    if (i < n && json[i] == ',')
                    {
                        i++;
                        continue;
                    }
                    if (i < n && json[i] == '}')
                    {
                        i++;
                        break;
                    }
                }

                if (!string.IsNullOrWhiteSpace(ruta.Origen) && !string.IsNullOrWhiteSpace(ruta.Destino))
                {
                    lista.Agregar(ruta);
                }
            }

            SaltarEspacios(json, ref i);
            if (i < n && json[i] == ',')
            {
                i++;
                continue;
            }
            if (i < n && json[i] == ']')
            {
                i++;
                break;
            }
        }

        return lista.AArreglo();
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
                    string hex = s.Substring(i, 4);
                    if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int code))
                    {
                        sb.Append((char)code);
                        i += 4;
                    }
                    else return false;
                    break;
                default: sb.Append(esc); break;
            }
        }

        return false;
    }
}
