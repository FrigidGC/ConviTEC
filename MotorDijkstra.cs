using System;

namespace ConviTEC;

public static class MotorDijkstra
{
    public static ResultadoDijkstra Calcular(GrafoMatrizAdyacencia grafo, string origen)
    {
        if (grafo == null) throw new ArgumentNullException(nameof(grafo));
        if (string.IsNullOrWhiteSpace(origen))
            throw new ArgumentException("El vértice de origen no puede estar vacío.", nameof(origen));

        int u = grafo.IndiceDe(origen.Trim());
        if (u < 0)
            throw new ArgumentException($"El vértice de origen '{origen}' no existe en el grafo.", nameof(origen));

        return Calcular(grafo, u);
    }

    public static ResultadoDijkstra Calcular(GrafoMatrizAdyacencia grafo, int indiceOrigen)
    {
        if (grafo == null) throw new ArgumentNullException(nameof(grafo));
        int n = grafo.CantidadVertices;
        if (indiceOrigen < 0 || indiceOrigen >= n)
            throw new ArgumentOutOfRangeException(nameof(indiceOrigen), "Índice de origen fuera de rango.");

        string verticeOrigen = grafo.ObtenerVertice(indiceOrigen);

        int[] dist = new int[n];
        bool[] visitado = new bool[n];
        int[] previo = new int[n];

        for (int i = 0; i < n; i++)
        {
            dist[i] = GrafoMatrizAdyacencia.Infinito;
            visitado[i] = false;
            previo[i] = -1;
        }

        dist[indiceOrigen] = 0;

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

            if (minIdx == -1) break;
            visitado[minIdx] = true;

            for (int j = 0; j < n; j++)
            {
                if (!visitado[j] && grafo.ExisteArista(minIdx, j))
                {
                    int peso = grafo.ObtenerPeso(minIdx, j);
                    if (dist[minIdx] + peso < dist[j])
                    {
                        dist[j] = dist[minIdx] + peso;
                        previo[j] = minIdx;
                    }
                }
            }
        }

        return new ResultadoDijkstra(indiceOrigen, verticeOrigen, dist, previo, visitado, n);
    }

    public static ResultadoDijkstra Calcular(int[,] matrizPesos, int cantidadVertices, int indiceOrigen)
    {
        if (matrizPesos == null) throw new ArgumentNullException(nameof(matrizPesos));
        int n = cantidadVertices;
        if (indiceOrigen < 0 || indiceOrigen >= n)
            throw new ArgumentOutOfRangeException(nameof(indiceOrigen), "Índice de origen fuera de rango.");

        int[] dist = new int[n];
        bool[] visitado = new bool[n];
        int[] previo = new int[n];

        for (int i = 0; i < n; i++)
        {
            dist[i] = GrafoMatrizAdyacencia.Infinito;
            visitado[i] = false;
            previo[i] = -1;
        }

        dist[indiceOrigen] = 0;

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

            if (minIdx == -1) break;
            visitado[minIdx] = true;

            for (int j = 0; j < n; j++)
            {
                int peso = matrizPesos[minIdx, j];
                if (!visitado[j] && peso > 0 && peso < GrafoMatrizAdyacencia.Infinito)
                {
                    if (dist[minIdx] + peso < dist[j])
                    {
                        dist[j] = dist[minIdx] + peso;
                        previo[j] = minIdx;
                    }
                }
            }
        }

        return new ResultadoDijkstra(indiceOrigen, "", dist, previo, visitado, n);
    }
}
