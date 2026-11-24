using System;

namespace ConviTEC;

public class NodoAVL<TValue>
{
    public string Clave { get; set; }
    public TValue Valor { get; set; }
    public int Altura { get; set; } = 1;
    public NodoAVL<TValue>? Izquierdo { get; set; }
    public NodoAVL<TValue>? Derecho { get; set; }

    public NodoAVL(string clave, TValue valor)
    {
        Clave = clave;
        Valor = valor;
    }
}

public class ArbolAVL<TValue>
{
    private NodoAVL<TValue>? _raiz;
    private int _cantidad;

    public int Cantidad => _cantidad;
    public bool EstaVacio => _cantidad == 0;
    public int Altura => AlturaDe(_raiz);

    public void InsertarOActualizar(string clave, TValue valor)
    {
        if (string.IsNullOrWhiteSpace(clave))
            throw new ArgumentException("La clave no puede estar vacía.");
        _raiz = Insertar(_raiz, clave.Trim(), valor);
    }

    public bool IntentarBuscar(string clave, out TValue valor)
    {
        valor = default!;
        if (string.IsNullOrWhiteSpace(clave)) return false;

        string buscada = clave.Trim();
        for (NodoAVL<TValue>? actual = _raiz; actual != null;)
        {
            int cmp = Comparar(buscada, actual.Clave);
            if (cmp == 0)
            {
                valor = actual.Valor;
                return true;
            }
            actual = cmp < 0 ? actual.Izquierdo : actual.Derecho;
        }
        return false;
    }

    public TValue? Buscar(string clave) =>
        IntentarBuscar(clave, out TValue v) ? v : default;

    public bool ContieneClave(string clave) =>
        IntentarBuscar(clave, out _);

    public TValue[] RecorridoInOrden()
    {
        if (_cantidad == 0) return Array.Empty<TValue>();
        var res = new TValue[_cantidad];
        int i = 0;
        InOrden(_raiz, res, ref i);
        return res;
    }

    public TValue[] RecorridoPreOrden()
    {
        if (_cantidad == 0) return Array.Empty<TValue>();
        var res = new TValue[_cantidad];
        int i = 0;
        PreOrden(_raiz, res, ref i);
        return res;
    }

    public TValue[] RecorridoPostOrden()
    {
        if (_cantidad == 0) return Array.Empty<TValue>();
        var res = new TValue[_cantidad];
        int i = 0;
        PostOrden(_raiz, res, ref i);
        return res;
    }

    public void Limpiar()
    {
        _raiz = null;
        _cantidad = 0;
    }

    private NodoAVL<TValue> Insertar(NodoAVL<TValue>? nodo, string clave, TValue valor)
    {
        if (nodo == null)
        {
            _cantidad++;
            return new NodoAVL<TValue>(clave, valor);
        }

        int cmp = Comparar(clave, nodo.Clave);
        if (cmp < 0) nodo.Izquierdo = Insertar(nodo.Izquierdo, clave, valor);
        else if (cmp > 0) nodo.Derecho = Insertar(nodo.Derecho, clave, valor);
        else
        {
            nodo.Valor = valor;
            return nodo;
        }

        ActualizarAltura(nodo);
        return nodo;
    }

    private static void InOrden(NodoAVL<TValue>? n, TValue[] res, ref int i)
    {
        if (n == null) return;
        InOrden(n.Izquierdo, res, ref i);
        res[i++] = n.Valor;
        InOrden(n.Derecho, res, ref i);
    }

    private static void PreOrden(NodoAVL<TValue>? n, TValue[] res, ref int i)
    {
        if (n == null) return;
        res[i++] = n.Valor;
        PreOrden(n.Izquierdo, res, ref i);
        PreOrden(n.Derecho, res, ref i);
    }

    private static void PostOrden(NodoAVL<TValue>? n, TValue[] res, ref int i)
    {
        if (n == null) return;
        PostOrden(n.Izquierdo, res, ref i);
        PostOrden(n.Derecho, res, ref i);
        res[i++] = n.Valor;
    }

    private static int AlturaDe(NodoAVL<TValue>? n) => n?.Altura ?? 0;

    private static void ActualizarAltura(NodoAVL<TValue> n) =>
        n.Altura = 1 + Math.Max(AlturaDe(n.Izquierdo), AlturaDe(n.Derecho));

    private static int Comparar(string a, string b) =>
        string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
}
