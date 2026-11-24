using System;

namespace ConviTEC;

public class GrafoMatrizAdyacencia
{
    public const int Infinito = int.MaxValue / 4;

    private string[] _vertices;
    private int[,] _matrizPesos;
    private string[,] _matrizRutas;
    private int _cantidadVertices;
    private int _cantidadAristas;

    public GrafoMatrizAdyacencia(int capacidadInicial = 16)
    {
        int cap = capacidadInicial < 4 ? 16 : capacidadInicial;
        _vertices = new string[cap];
        _matrizPesos = new int[cap, cap];
        _matrizRutas = new string[cap, cap];
        InicializarMatrices(_matrizPesos, _matrizRutas, cap);
    }

    public int CantidadVertices => _cantidadVertices;
    public int CantidadAristas => _cantidadAristas;

    public int IndiceDe(string nombre) =>
        string.IsNullOrWhiteSpace(nombre) ? -1 : IndiceDeLimpio(nombre.Trim());

    public bool ContieneVertice(string nombre) => IndiceDe(nombre) >= 0;

    public string ObtenerVertice(int indice) => _vertices[ValidarVertice(indice)];

    public string[] ObtenerVertices()
    {
        if (_cantidadVertices == 0) return Array.Empty<string>();
        var copia = new string[_cantidadVertices];
        Array.Copy(_vertices, copia, _cantidadVertices);
        return copia;
    }

    public int AgregarVertice(string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
            throw new ArgumentException("El nombre de la ubicación no puede estar vacío.");

        return ObtenerOAgregarLimpio(nombre.Trim());
    }

    public void AgregarAristaBidireccional(string origen, string destino, int tiempoMin, string codigoRuta = "")
    {
        if (string.IsNullOrWhiteSpace(origen) || string.IsNullOrWhiteSpace(destino))
            throw new ArgumentException("Origen y destino son obligatorios.");
        if (tiempoMin <= 0)
            throw new ArgumentException("El tiempo de traslado debe ser mayor a cero.");

        string o = origen.Trim(), d = destino.Trim();
        if (string.Equals(o, d, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Una ruta no puede conectar una ubicación consigo misma.");

        int u = ObtenerOAgregarLimpio(o);
        int v = ObtenerOAgregarLimpio(d);

        if (_matrizPesos[u, v] == Infinito)
            _cantidadAristas++;

        string codigo = codigoRuta?.Trim() ?? "";
        _matrizPesos[u, v] = tiempoMin;
        _matrizPesos[v, u] = tiempoMin;
        _matrizRutas[u, v] = codigo;
        _matrizRutas[v, u] = codigo;
    }

    public void AgregarRuta(Ruta ruta)
    {
        if (ruta == null) throw new ArgumentNullException(nameof(ruta));
        AgregarAristaBidireccional(ruta.Origen, ruta.Destino, ruta.TiempoMin, ruta.Codigo);
    }

    public int ObtenerPeso(int u, int v) => _matrizPesos[ValidarVertice(u), ValidarVertice(v)];

    public int ObtenerPeso(string origen, string destino)
    {
        int u = IndiceDe(origen), v = IndiceDe(destino);
        return u >= 0 && v >= 0 ? _matrizPesos[u, v] : Infinito;
    }

    public string ObtenerCodigoRuta(int u, int v) => _matrizRutas[ValidarVertice(u), ValidarVertice(v)];

    public string ObtenerCodigoRuta(string origen, string destino)
    {
        int u = IndiceDe(origen), v = IndiceDe(destino);
        return u >= 0 && v >= 0 ? _matrizRutas[u, v] : "";
    }

    public bool ExisteArista(int u, int v) => ObtenerPeso(u, v) < Infinito && u != v;

    public bool ExisteArista(string origen, string destino)
    {
        int u = IndiceDe(origen), v = IndiceDe(destino);
        return u >= 0 && v >= 0 && u != v && _matrizPesos[u, v] < Infinito;
    }

    public Ruta[] ObtenerAristas()
    {
        if (_cantidadAristas == 0) return Array.Empty<Ruta>();
        var aristas = new Ruta[_cantidadAristas];
        int k = 0;
        for (int i = 0; i < _cantidadVertices; i++)
        {
            for (int j = i + 1; j < _cantidadVertices; j++)
            {
                if (_matrizPesos[i, j] < Infinito)
                {
                    aristas[k++] = new Ruta
                    {
                        Codigo = _matrizRutas[i, j],
                        Origen = _vertices[i],
                        Destino = _vertices[j],
                        TiempoMin = _matrizPesos[i, j]
                    };
                }
            }
        }
        return aristas;
    }

    public void Limpiar()
    {
        for (int i = 0; i < _cantidadVertices; i++)
        {
            _vertices[i] = "";
            for (int j = 0; j < _cantidadVertices; j++)
            {
                _matrizPesos[i, j] = i == j ? 0 : Infinito;
                _matrizRutas[i, j] = "";
            }
        }
        _cantidadVertices = 0;
        _cantidadAristas = 0;
    }

    private int IndiceDeLimpio(string limpio)
    {
        for (int i = 0; i < _cantidadVertices; i++)
            if (string.Equals(_vertices[i], limpio, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    private int ObtenerOAgregarLimpio(string limpio)
    {
        int existente = IndiceDeLimpio(limpio);
        if (existente >= 0) return existente;

        if (_cantidadVertices == _vertices.Length)
            ExpandirCapacidad();

        int idx = _cantidadVertices++;
        _vertices[idx] = limpio;
        return idx;
    }

    private void ExpandirCapacidad()
    {
        int nuevaCap = _vertices.Length * 2;
        var nuevosVertices = new string[nuevaCap];
        var nuevosPesos = new int[nuevaCap, nuevaCap];
        var nuevasRutas = new string[nuevaCap, nuevaCap];

        InicializarMatrices(nuevosPesos, nuevasRutas, nuevaCap);
        Array.Copy(_vertices, nuevosVertices, _cantidadVertices);

        for (int i = 0; i < _cantidadVertices; i++)
        {
            for (int j = 0; j < _cantidadVertices; j++)
            {
                nuevosPesos[i, j] = _matrizPesos[i, j];
                nuevasRutas[i, j] = _matrizRutas[i, j];
            }
        }

        _vertices = nuevosVertices;
        _matrizPesos = nuevosPesos;
        _matrizRutas = nuevasRutas;
    }

    private static void InicializarMatrices(int[,] pesos, string[,] rutas, int n)
    {
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                pesos[i, j] = i == j ? 0 : Infinito;
                rutas[i, j] = "";
            }
        }
    }

    private int ValidarVertice(int indice) =>
        indice >= 0 && indice < _cantidadVertices
            ? indice
            : throw new IndexOutOfRangeException($"Índice de vértice fuera de rango: {indice}.");
}
