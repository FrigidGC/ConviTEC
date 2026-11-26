using System;

namespace ConviTEC;

public class ResultadoDijkstra
{
    public int IndiceOrigen { get; }
    public string VerticeOrigen { get; }
    public int[] Distancias { get; }
    public int[] Previo { get; }
    public bool[] Visitados { get; }
    public int CantidadVertices { get; }

    public ResultadoDijkstra(
        int indiceOrigen,
        string verticeOrigen,
        int[] distancias,
        int[] previo,
        bool[] visitados,
        int cantidadVertices)
    {
        IndiceOrigen = indiceOrigen;
        VerticeOrigen = verticeOrigen ?? "";
        Distancias = distancias ?? Array.Empty<int>();
        Previo = previo ?? Array.Empty<int>();
        Visitados = visitados ?? Array.Empty<bool>();
        CantidadVertices = cantidadVertices;
    }

    public bool ExisteRutaHacia(int indiceDestino)
    {
        if (indiceDestino < 0 || indiceDestino >= CantidadVertices) return false;
        return Distancias[indiceDestino] < GrafoMatrizAdyacencia.Infinito;
    }

    public int ObtenerDistancia(int indiceDestino)
    {
        if (indiceDestino < 0 || indiceDestino >= CantidadVertices)
            return GrafoMatrizAdyacencia.Infinito;
        return Distancias[indiceDestino];
    }

    public int[] ReconstruirCaminoIndices(int indiceDestino)
    {
        if (!ExisteRutaHacia(indiceDestino))
            return Array.Empty<int>();

        if (IndiceOrigen == indiceDestino)
            return new int[] { IndiceOrigen };

        int count = 0;
        for (int curr = indiceDestino; curr != -1; curr = Previo[curr])
        {
            count++;
            if (curr == IndiceOrigen) break;
        }

        var camino = new int[count];
        int idx = count - 1;
        for (int curr = indiceDestino; curr != -1; curr = Previo[curr])
        {
            camino[idx--] = curr;
            if (curr == IndiceOrigen) break;
        }

        return camino;
    }

    public string[] ReconstruirCamino(int indiceDestino, GrafoMatrizAdyacencia grafo)
    {
        if (grafo == null) throw new ArgumentNullException(nameof(grafo));
        int[] indices = ReconstruirCaminoIndices(indiceDestino);
        if (indices.Length == 0) return Array.Empty<string>();

        var vertices = new string[indices.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            vertices[i] = grafo.ObtenerVertice(indices[i]);
        }
        return vertices;
    }

    public string[] ObtenerCodigosRutas(int indiceDestino, GrafoMatrizAdyacencia grafo)
    {
        if (grafo == null) throw new ArgumentNullException(nameof(grafo));
        int[] indices = ReconstruirCaminoIndices(indiceDestino);
        if (indices.Length <= 1) return Array.Empty<string>();

        var codigos = new string[indices.Length - 1];
        for (int i = 0; i < codigos.Length; i++)
        {
            codigos[i] = grafo.ObtenerCodigoRuta(indices[i], indices[i + 1]);
        }
        return codigos;
    }
}
