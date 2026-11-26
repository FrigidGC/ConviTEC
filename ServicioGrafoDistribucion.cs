using System;
using System.IO;

namespace ConviTEC;

public class ServicioGrafoDistribucion
{
    private readonly GrafoMatrizAdyacencia _grafo; //Solo se define una vez, asi evitamos borrarlo todo por accidente

    public ServicioGrafoDistribucion(string rutaArchivo = "data/rutas.json")
    {
        _grafo = new GrafoMatrizAdyacencia(16);
        CargarDesdeJson(rutaArchivo);
    }    

    public GrafoMatrizAdyacencia ObtenerGrafo() => _grafo;

    public string[] ObtenerDestinosValidos(string sedeActual) //Recorrido BFS del grafo
    {
        // verificar que se tenga un indice valido
        int indiceOrigen = _grafo.IndiceDe(sedeActual); //Obtiene el indice en la matriz para saber donde estamos parados
        if(indiceOrigen < 0 ) return Array.Empty<string>(); 

        //Definir variables
        int totalNodos = _grafo.CantidadVertices;
        bool[] visitado = new bool[totalNodos]; //Aqui tenemos una lista y se sabe que cada indice va a ser un nodo en especifico, entonces simplemente es saber si esta visitado o no
        var cola = new Cola<int>();

        //Hay que empezar desde la sedeActual
        visitado[indiceOrigen] = true; //Se visita el origen de una 
        cola.Encolar(indiceOrigen); //Es el primer nodo a visitar


        //Recorrer BFS
        while (!cola.EstaVacia)//mientras no este vacia
        {
            int Actual = cola.Desencolar();

            for(int vecino = 0; vecino < totalNodos; vecino++)
            {
                if(!visitado[vecino] && _grafo.ExisteArista(Actual, vecino)) //Si el vecino no ha sido visitado Y existe su conexion
                {
                    visitado[vecino] = true;
                    cola.Encolar(vecino);
                }
            }
        }

        //Guardar visitados 
        var destinos = new ArregloDinamico<string>();
        for(int i = 0; i < totalNodos; i++)
        {
            if(visitado[i] && i != indiceOrigen) 
            {
                destinos.Agregar(_grafo.ObtenerVertice(i));
            }
        }
        return destinos.AArreglo();
    }

    private void CargarMapaOficialRespaldo() //Por si no sirve JSON
    {
        _grafo.AgregarAristaBidireccional("Liberia (Sede)", "Cañas", 65, "R01");

        // Bloque conectado (Valle Central, Pacífico y Caribe)
        _grafo.AgregarAristaBidireccional("Puntarenas", "Orotina", 45, "R02");
        _grafo.AgregarAristaBidireccional("Puntarenas", "Alajuela (Sede)", 80, "R03");
        _grafo.AgregarAristaBidireccional("Orotina", "Alajuela (Sede)", 55, "R04");
        _grafo.AgregarAristaBidireccional("Alajuela (Sede)", "San José (Sede)", 35, "R05");
        _grafo.AgregarAristaBidireccional("Alajuela (Sede)", "Heredia", 20, "R06");
        _grafo.AgregarAristaBidireccional("Heredia", "San José (Sede)", 20, "R07");
        _grafo.AgregarAristaBidireccional("San José (Sede)", "Cartago", 45, "R08");
        _grafo.AgregarAristaBidireccional("Cartago", "Paraíso", 15, "R09");
        _grafo.AgregarAristaBidireccional("Paraíso", "Turrialba", 45, "R10");
        _grafo.AgregarAristaBidireccional("San José (Sede)", "Guápiles", 70, "R11");
        _grafo.AgregarAristaBidireccional("Guápiles", "Siquirres", 55, "R12");
        _grafo.AgregarAristaBidireccional("Siquirres", "Limón (Sede)", 65, "R13");
        _grafo.AgregarAristaBidireccional("Turrialba", "Limón (Sede)", 75, "R14");
        _grafo.AgregarAristaBidireccional("Guápiles", "Turrialba", 80, "R15");
    }

    private void CargarDesdeJson(string rutaArchivo = "data/rutas.json")
    {
        if (!File.Exists(rutaArchivo)) //Verificar que si exista
        {
            CargarMapaOficialRespaldo();
            return;
        }

        string[] lineas = File.ReadAllLines(rutaArchivo);
        foreach(var linea in lineas)
        {
            //Leer variables
           string codigo  = ExtraerValorTexto(linea, "codigo");
           string origen  = ExtraerValorTexto(linea, "origen");
           string destino = ExtraerValorTexto(linea, "destino");
           int tiempo  = ExtraerValorEntero(linea, "tiempoMin");

            //escribirlas en el grafo
            if(origen != "" && destino != "" && tiempo > 0)
            {
                _grafo.AgregarAristaBidireccional(origen, destino, tiempo, codigo);
            }
            
        }
        // Si el JSON estaba vacio/mal escrito
        if(_grafo.CantidadAristas == 0)
        {
            CargarMapaOficialRespaldo();
        }
    }
    public bool EsDestinoValido(string sedeActual, string destino)
    {
    string[] validos = ObtenerDestinosValidos(sedeActual); //Buscar destintos directos
    for (int i = 0; i < validos.Length; i++)
    {                                                   //Ignorar mayusculas/minuscuilas
        if (string.Equals(validos[i], destino.Trim(), StringComparison.OrdinalIgnoreCase))
            return true;
    }
    return false;
    }
    private string ExtraerValorTexto(string linea, string clave)
    {
        int posClave = linea.IndexOf("\"" + clave + "\"");
        if (posClave < 0) return "";

        int posDosPuntos = linea.IndexOf(':', posClave);
        if (posDosPuntos < 0) return "";

        int comillaInicio = linea.IndexOf('"', posDosPuntos + 1);
        if (comillaInicio < 0) return "";

        int comillaFin = linea.IndexOf('"', comillaInicio + 1);
        if (comillaFin < 0) return "";

        return linea.Substring(comillaInicio + 1, comillaFin - comillaInicio - 1).Trim();
    }

    private int ExtraerValorEntero(string linea, string clave)
    {
        int posClave = linea.IndexOf("\"" + clave + "\"");
        if (posClave < 0) return 0;

        int posDosPuntos = linea.IndexOf(':', posClave);
        if (posDosPuntos < 0) return 0;

        // Buscamos donde termina el número (en una coma ',' o en la llave '}')
        int posLlave = linea.IndexOf('}', posDosPuntos + 1);
        int posComa = linea.IndexOf(',', posDosPuntos + 1);
        int posFin = (posLlave >= 0 && posComa >= 0)
            ? Math.Min(posLlave, posComa)
            : Math.Max(posLlave, posComa);

        if (posFin < 0) return 0;

        string textoNumero = linea.Substring(posDosPuntos + 1, posFin - posDosPuntos - 1).Trim();
        return int.TryParse(textoNumero, out int valor) ? valor : 0;
    }   

    }
