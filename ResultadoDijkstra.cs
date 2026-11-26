using System;

namespace ConviTEC;

public class ResultadoDijkstra
{
    private readonly GrafoMatrizAdyacencia _grafo;
    private readonly int _indiceOrigen;
    private readonly int[] _distancias;
    private readonly int[] _padres;

    public ResultadoDijkstra(GrafoMatrizAdyacencia grafo, int indiceOrigen, int[] distancias, int[] padres)
    {
        _grafo = grafo;
        _indiceOrigen = indiceOrigen;
        _distancias = distancias;
        _padres = padres;
    }

    // 1. Devuelve los minutos mínimos hacia un destino (o Infinito si no se puede llegar)
    public int ObtenerDistanciaHacia(string destino)
    {
        // Si el indice origen es menor a 0, no existe la distancia a tal
        if (_indiceOrigen < 0) return GrafoMatrizAdyacencia.Infinito;

        int indiceDestino = _grafo.IndiceDe(destino); // Obtener el indice, ya que tenemos un string en este caso
        if (indiceDestino < 0) return GrafoMatrizAdyacencia.Infinito; // Lo mismo que la anterior

        return _distancias[indiceDestino]; // Esto de aqui tiene guardada todas las distancias de un punto
    }

    // 2. Devuelve true si hay camino válido desde el origen hasta el destino
    public bool EsAlcanzable(string destino)
    {
        return ObtenerDistanciaHacia(destino) < GrafoMatrizAdyacencia.Infinito;
    }

    // 3. Reconstruye el camino tramo por tramo retrocediendo en _padres[]
    public Ruta[] ObtenerCaminoHacia(string destino)
    {
        int indiceDestino = _grafo.IndiceDe(destino);
        if (indiceDestino < 0 || !EsAlcanzable(destino) || indiceDestino == _indiceOrigen)
            return Array.Empty<Ruta>();

        int pasos = 0;
        int actual = indiceDestino;

        // Ocupamos saber primero cuantos pasos se dieron para ir rellenando esto mismo
        while (actual != _indiceOrigen && actual != -1)
        {
            pasos = pasos + 1;
            actual = _padres[actual]; // regresamos ya que aqui se guarda el camino inmediatamente mas corto
        }

        Ruta[] camino = new Ruta[pasos];
        actual = indiceDestino;

        for (int i = pasos - 1; i >= 0; i--) // Ir reconstruyendo la ruta
        {
            int anterior = _padres[actual];

            camino[i] = new Ruta
            {
                Codigo    = _grafo.ObtenerCodigoRuta(anterior, actual),
                Origen    = _grafo.ObtenerVertice(anterior),
                Destino   = _grafo.ObtenerVertice(actual),
                TiempoMin = _grafo.ObtenerPeso(anterior, actual)
            };

            actual = anterior;
        }

        return camino;
    }

    // --- Métodos por índice requeridos por ServicioGrafoDistribucion ---

    public int ObtenerDistancia(int indiceDestino)
    {
        if (_indiceOrigen < 0 || indiceDestino < 0 || indiceDestino >= _distancias.Length)
            return GrafoMatrizAdyacencia.Infinito;

        return _distancias[indiceDestino];
    }

    public bool ExisteRutaHacia(int indiceDestino)
    {
        return ObtenerDistancia(indiceDestino) < GrafoMatrizAdyacencia.Infinito;
    }

    public string[] ReconstruirCamino(int indiceDestino, GrafoMatrizAdyacencia grafo)
    {
        if (!ExisteRutaHacia(indiceDestino)) return Array.Empty<string>();
        if (indiceDestino == _indiceOrigen) return new[] { grafo.ObtenerVertice(_indiceOrigen) };

        int pasos = 0;
        int actual = indiceDestino;
        while (actual != _indiceOrigen && actual != -1)
        {
            pasos++;
            actual = _padres[actual];
        }

        string[] ubicaciones = new string[pasos + 1];
        actual = indiceDestino;
        for (int i = pasos; i >= 0; i--)
        {
            ubicaciones[i] = grafo.ObtenerVertice(actual);
            if (actual == _indiceOrigen) break;
            actual = _padres[actual];
        }

        return ubicaciones;
    }

    public string[] ObtenerCodigosRutas(int indiceDestino, GrafoMatrizAdyacencia grafo)
    {
        if (!ExisteRutaHacia(indiceDestino) || indiceDestino == _indiceOrigen)
            return Array.Empty<string>();

        int pasos = 0;
        int actual = indiceDestino;
        while (actual != _indiceOrigen && actual != -1)
        {
            pasos++;
            actual = _padres[actual];
        }

        string[] codigos = new string[pasos];
        actual = indiceDestino;
        for (int i = pasos - 1; i >= 0; i--)
        {
            int anterior = _padres[actual];
            codigos[i] = grafo.ObtenerCodigoRuta(anterior, actual);
            actual = anterior;
        }

        return codigos;
    }
}