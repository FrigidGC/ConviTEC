using System;

namespace ConviTEC;

public class ArregloDinamico<T>
{
    private T[] _datos;
    private int _cantidad;

    public ArregloDinamico(int capacidadInicial = 8)
    {
        _datos = new T[capacidadInicial < 1 ? 8 : capacidadInicial];
    }

    public int Cantidad => _cantidad;
    public bool EstaVacia => _cantidad == 0;

    public T this[int indice]
    {
        get => _datos[ValidarIndice(indice)];
        set => _datos[ValidarIndice(indice)] = value;
    }

    public void Agregar(T item)
    {
        if (_cantidad == _datos.Length)
        {
            var nuevo = new T[_datos.Length * 2];
            Array.Copy(_datos, nuevo, _cantidad);
            _datos = nuevo;
        }
        _datos[_cantidad++] = item;
    }

    public bool QuitarEn(int indice)
    {
        if (indice < 0 || indice >= _cantidad) return false;
        int mover = _cantidad - indice - 1;
        if (mover > 0) Array.Copy(_datos, indice + 1, _datos, indice, mover);
        _datos[--_cantidad] = default!;
        return true;
    }

    public int IndiceDe(Func<T, bool> criterio)
    {
        for (int i = 0; i < _cantidad; i++)
            if (criterio(_datos[i])) return i;
        return -1;
    }

    public T? Buscar(Func<T, bool> criterio)
    {
        int idx = IndiceDe(criterio);
        return idx >= 0 ? _datos[idx] : default;
    }

    public void Limpiar()
    {
        if (_cantidad > 0)
        {
            Array.Clear(_datos, 0, _cantidad);
            _cantidad = 0;
        }
    }

    public T[] AArreglo()
    {
        if (_cantidad == 0) return Array.Empty<T>();
        var copia = new T[_cantidad];
        Array.Copy(_datos, copia, _cantidad);
        return copia;
    }

    private int ValidarIndice(int indice) =>
        indice >= 0 && indice < _cantidad
            ? indice
            : throw new IndexOutOfRangeException($"Índice fuera de rango: {indice}.");
}

public class ListaDoblementeEnlazada<T>
{
    private sealed class Nodo
    {
        public T Valor;
        public Nodo? Anterior;
        public Nodo? Siguiente;
        public Nodo(T valor) => Valor = valor;
    }

    private Nodo? _cabeza;
    private Nodo? _cola;
    private int _cantidad;

    public int Cantidad => _cantidad;
    public bool EstaVacia => _cantidad == 0;

    public void AgregarInicio(T valor)
    {
        var nuevo = new Nodo(valor);
        if (_cabeza == null) _cabeza = _cola = nuevo;
        else
        {
            nuevo.Siguiente = _cabeza;
            _cabeza.Anterior = nuevo;
            _cabeza = nuevo;
        }
        _cantidad++;
    }

    public void AgregarFinal(T valor)
    {
        var nuevo = new Nodo(valor);
        if (_cola == null) _cabeza = _cola = nuevo;
        else
        {
            nuevo.Anterior = _cola;
            _cola.Siguiente = nuevo;
            _cola = nuevo;
        }
        _cantidad++;
    }

    public T ObtenerPrimero() =>
        _cabeza != null ? _cabeza.Valor : throw new InvalidOperationException("La lista está vacía.");

    public T ObtenerUltimo() =>
        _cola != null ? _cola.Valor : throw new InvalidOperationException("La lista está vacía.");

    public T QuitarPrimero() => Quitar(_cabeza);
    public T QuitarUltimo() => Quitar(_cola);

    public T? Buscar(Func<T, bool> criterio)
    {
        Nodo? nodo = BuscarNodo(criterio);
        return nodo != null ? nodo.Valor : default;
    }

    public bool Existe(Func<T, bool> criterio) => BuscarNodo(criterio) != null;

    public bool Eliminar(Func<T, bool> criterio)
    {
        Nodo? nodo = BuscarNodo(criterio);
        if (nodo == null) return false;
        Desenlazar(nodo);
        return true;
    }

    public void Limpiar()
    {
        _cabeza = _cola = null;
        _cantidad = 0;
    }

    public T[] AArreglo()
    {
        if (_cantidad == 0) return Array.Empty<T>();
        var res = new T[_cantidad];
        int i = 0;
        for (Nodo? actual = _cabeza; actual != null; actual = actual.Siguiente)
            res[i++] = actual.Valor;
        return res;
    }

    private T Quitar(Nodo? nodo)
    {
        if (nodo == null) throw new InvalidOperationException("La lista está vacía.");
        T valor = nodo.Valor;
        Desenlazar(nodo);
        return valor;
    }

    private Nodo? BuscarNodo(Func<T, bool> criterio)
    {
        for (Nodo? actual = _cabeza; actual != null; actual = actual.Siguiente)
            if (criterio(actual.Valor)) return actual;
        return null;
    }

    private void Desenlazar(Nodo nodo)
    {
        if (nodo.Anterior != null) nodo.Anterior.Siguiente = nodo.Siguiente;
        else _cabeza = nodo.Siguiente;

        if (nodo.Siguiente != null) nodo.Siguiente.Anterior = nodo.Anterior;
        else _cola = nodo.Anterior;

        nodo.Anterior = null;
        nodo.Siguiente = null;
        _cantidad--;
    }
}

public class Cola<T>
{
    private readonly ListaDoblementeEnlazada<T> _elementos = new();

    public int Cantidad => _elementos.Cantidad;
    public bool EstaVacia => _elementos.EstaVacia;

    public void Encolar(T item) => _elementos.AgregarFinal(item);
    public T Desencolar() => _elementos.QuitarPrimero();
    public T VerFrente() => _elementos.ObtenerPrimero();
    public bool Eliminar(Func<T, bool> criterio) => _elementos.Eliminar(criterio);
    public void Limpiar() => _elementos.Limpiar();
    public T[] AArreglo() => _elementos.AArreglo();
}
