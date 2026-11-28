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

    public bool Eliminar(string clave)
    {
        if (string.IsNullOrWhiteSpace(clave) || _raiz == null) return false;
        _raiz = EliminarNodo(_raiz, clave.Trim(), out bool eliminado);
        if (eliminado) _cantidad--;
        return eliminado;
    }

    public TValue[] Filtrar(Func<TValue, bool> criterio)
    {
        if (criterio == null) throw new ArgumentNullException(nameof(criterio));
        if (_cantidad == 0) return Array.Empty<TValue>();

        var coincidencias = new ArregloDinamico<TValue>();
        FiltrarInOrden(_raiz, criterio, coincidencias);
        return coincidencias.AArreglo();
    }

    public int Contar(Func<TValue, bool> criterio)
    {
        if (criterio == null) throw new ArgumentNullException(nameof(criterio));
        return ContarNodos(_raiz, criterio);
    }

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

    public bool EstaBalanceado() => VerificarInvariante(_raiz, null, null);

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
        return Balancear(nodo);
    }

    private static NodoAVL<TValue>? EliminarNodo(NodoAVL<TValue>? nodo, string clave, out bool eliminado)
    {
        if (nodo == null)
        {
            eliminado = false;
            return null;
        }

        int cmp = Comparar(clave, nodo.Clave);
        if (cmp < 0)
        {
            nodo.Izquierdo = EliminarNodo(nodo.Izquierdo, clave, out eliminado);
        }
        else if (cmp > 0)
        {
            nodo.Derecho = EliminarNodo(nodo.Derecho, clave, out eliminado);
        }
        else
        {
            eliminado = true;
            if (nodo.Izquierdo == null) return nodo.Derecho;
            if (nodo.Derecho == null) return nodo.Izquierdo;

            NodoAVL<TValue> sucesor = ObtenerMinimo(nodo.Derecho);
            nodo.Clave = sucesor.Clave;
            nodo.Valor = sucesor.Valor;
            nodo.Derecho = EliminarMinimo(nodo.Derecho);
        }

        if (!eliminado) return nodo;

        ActualizarAltura(nodo);
        return Balancear(nodo);
    }

    private static NodoAVL<TValue> ObtenerMinimo(NodoAVL<TValue> nodo)
    {
        while (nodo.Izquierdo != null) nodo = nodo.Izquierdo;
        return nodo;
    }

    private static NodoAVL<TValue>? EliminarMinimo(NodoAVL<TValue> nodo)
    {
        if (nodo.Izquierdo == null) return nodo.Derecho;
        nodo.Izquierdo = EliminarMinimo(nodo.Izquierdo);
        ActualizarAltura(nodo);
        return Balancear(nodo);
    }

    private static void FiltrarInOrden(NodoAVL<TValue>? nodo, Func<TValue, bool> criterio, ArregloDinamico<TValue> salida)
    {
        if (nodo == null) return;
        FiltrarInOrden(nodo.Izquierdo, criterio, salida);
        if (criterio(nodo.Valor)) salida.Agregar(nodo.Valor);
        FiltrarInOrden(nodo.Derecho, criterio, salida);
    }

    private static int ContarNodos(NodoAVL<TValue>? nodo, Func<TValue, bool> criterio)
    {
        if (nodo == null) return 0;
        int actual = criterio(nodo.Valor) ? 1 : 0;
        return actual + ContarNodos(nodo.Izquierdo, criterio) + ContarNodos(nodo.Derecho, criterio);
    }

    private static NodoAVL<TValue> Balancear(NodoAVL<TValue> nodo)
    {
        int fe = FactorEquilibrio(nodo);

        if (fe > 1)
        {
            if (FactorEquilibrio(nodo.Izquierdo) < 0)
                nodo.Izquierdo = RotarIzquierda(nodo.Izquierdo!);
            return RotarDerecha(nodo);
        }

        if (fe < -1)
        {
            if (FactorEquilibrio(nodo.Derecho) > 0)
                nodo.Derecho = RotarDerecha(nodo.Derecho!);
            return RotarIzquierda(nodo);
        }

        return nodo;
    }

    private static NodoAVL<TValue> RotarDerecha(NodoAVL<TValue> y)
    {
        NodoAVL<TValue> x = y.Izquierdo!;
        NodoAVL<TValue>? t2 = x.Derecho;

        x.Derecho = y;
        y.Izquierdo = t2;

        ActualizarAltura(y);
        ActualizarAltura(x);
        return x;
    }

    private static NodoAVL<TValue> RotarIzquierda(NodoAVL<TValue> x)
    {
        NodoAVL<TValue> y = x.Derecho!;
        NodoAVL<TValue>? t2 = y.Izquierdo;

        y.Izquierdo = x;
        x.Derecho = t2;

        ActualizarAltura(x);
        ActualizarAltura(y);
        return y;
    }

    private static bool VerificarInvariante(NodoAVL<TValue>? nodo, string? minClave, string? maxClave)
    {
        if (nodo == null) return true;
        if (minClave != null && Comparar(nodo.Clave, minClave) <= 0) return false;
        if (maxClave != null && Comparar(nodo.Clave, maxClave) >= 0) return false;

        int esperada = 1 + Math.Max(AlturaDe(nodo.Izquierdo), AlturaDe(nodo.Derecho));
        if (nodo.Altura != esperada || Math.Abs(FactorEquilibrio(nodo)) > 1) return false;

        return VerificarInvariante(nodo.Izquierdo, minClave, nodo.Clave) &&
               VerificarInvariante(nodo.Derecho, nodo.Clave, maxClave);
    }

    private static int FactorEquilibrio(NodoAVL<TValue>? n) =>
        n == null ? 0 : AlturaDe(n.Izquierdo) - AlturaDe(n.Derecho);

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
