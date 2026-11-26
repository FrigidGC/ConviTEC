using System;

namespace ConviTEC;

public static class MotorDijkstra
{
    public static ResultadoDijkstra Calcular(GrafoMatrizAdyacencia grafo, string nombreOrigen)
    {
        if (grafo == null) throw new ArgumentNullException(nameof(grafo));

        int indiceOrigen = grafo.IndiceDe(nombreOrigen);
        if (indiceOrigen < 0) // Revisar caso limite
        {
            return new ResultadoDijkstra(grafo, -1, Array.Empty<int>(), Array.Empty<int>());
        }

        return Calcular(grafo, indiceOrigen);
    }

    public static ResultadoDijkstra Calcular(GrafoMatrizAdyacencia grafo, int indiceOrigen)
    {
        if (grafo == null) throw new ArgumentNullException(nameof(grafo));

        int n = grafo.CantidadVertices;
        if (indiceOrigen < 0 || indiceOrigen >= n) // Revisar caso limite
        {
            return new ResultadoDijkstra(grafo, -1, Array.Empty<int>(), Array.Empty<int>());
        }

        // Inicializar listas
        int[] dist = new int[n];
        bool[] visitado = new bool[n];
        int[] padre = new int[n];

        for (int i = 0; i < n; i++)
        {
            dist[i] = GrafoMatrizAdyacencia.Infinito; // No vamos a saber las distancias hasta que empezemos a recorrer
            visitado[i] = false; // No hemos alistado nada
            padre[i] = -1; // nadie ha descubierto al valor, entonces no tiene padre
        }

        dist[indiceOrigen] = 0; // El origen no tiene distancia

        // Algoritmo dijkstra
        for (int paso = 0; paso < n; paso++) // ir viendo pasos
        {
            // Seleccionar el siguiente NODO
            int u = -1;
            int menorDist = GrafoMatrizAdyacencia.Infinito;

            for (int i = 0; i < n; i++)
            {
                if (!visitado[i] && dist[i] < menorDist) // Buscar el nodo NO visitado mas barato
                {
                    menorDist = dist[i];
                    u = i;
                }
            }

            if (u == -1) break;

            visitado[u] = true; // Lo marcamos como visitado

            // Exploracion y relajacion de aristas
            for (int v = 0; v < n; v++)
            {
                int peso = grafo.ObtenerPeso(u, v); // revisar del nodo fijado U, todas sus columnas (de la matriz de adyacencia)

                if (!visitado[v] && peso < GrafoMatrizAdyacencia.Infinito) // Los que ya fueron visitados se ignoran puesto que ya tienen una distancia minima fijada
                {
                    int nuevaDist = dist[u] + peso;

                    if (nuevaDist < dist[v]) // Si la distancia es menor a la distancia anterior
                    {
                        dist[v] = nuevaDist; // se cambian
                        padre[v] = u; // v tiene un nuevo padre, ya que se encontro una ruta mas corta desde u
                    }
                }
            }
        }

        return new ResultadoDijkstra(grafo, indiceOrigen, dist, padre);
    }
}