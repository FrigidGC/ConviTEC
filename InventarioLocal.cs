using System;

namespace ConviTEC;

/// <summary>
/// Contrato que la capa de mensajería usa para operar sobre el inventario DE ESTA SEDE.
/// Nunca se expone el inventario de otra sede: eso solo viaja por mensajes.
/// </summary>
public interface IInventarioLocal
{
    bool IntentarReservar(string codigo, int cantidad, out string motivo);
    bool ConfirmarReserva(string codigo, int cantidad);
    bool LiberarReserva(string codigo, int cantidad);

    /// <summary>Unidades disponibles, o -1 si el producto no existe en esta sede.</summary>
    int ObtenerDisponible(string codigo);

    /// <summary>Copias (no referencias) de todos los ítems, ordenadas por código.</summary>
    ItemInventario[] ObtenerSnapshot();

    ItemInventario[] ObtenerItems(string[] codigos);
}

/// <summary>Inventario local en memoria sobre el AVL del proyecto; todas las operaciones son atómicas (lock).</summary>
public sealed class InventarioLocal : IInventarioLocal
{
    private readonly ArbolAVL<ItemInventario> _arbol = new();
    private readonly object _lock = new();

    public int CantidadProductos { get { lock (_lock) return _arbol.Cantidad; } }

    /// <summary>Registra un producto nuevo o, si ya existe, le suma unidades.</summary>
    public void RegistrarProducto(Producto producto, int cantidadInicial)
    {
        if (producto == null) throw new ArgumentNullException(nameof(producto));
        if (string.IsNullOrWhiteSpace(producto.Codigo)) throw new ArgumentException("El código del producto es obligatorio.");
        if (cantidadInicial < 0) throw new ArgumentException("La cantidad inicial no puede ser negativa.");

        lock (_lock)
        {
            if (_arbol.IntentarBuscar(producto.Codigo, out ItemInventario? existente))
            {
                if (cantidadInicial > 0) existente.Agregar(cantidadInicial);
                return;
            }

            _arbol.InsertarOActualizar(producto.Codigo, new ItemInventario
            {
                Codigo = producto.Codigo.Trim(),
                Nombre = producto.Nombre,
                Descripcion = producto.Descripcion,
                Categoria = producto.Categoria,
                PrecioUnitario = producto.PrecioUnitario,
                CantidadDisponible = cantidadInicial
            });
        }
    }

    public bool AgregarUnidades(string codigo, int cantidad, out string motivo)
    {
        motivo = "";
        if (cantidad <= 0) { motivo = "La cantidad a agregar debe ser mayor a cero."; return false; }
        lock (_lock)
        {
            if (!_arbol.IntentarBuscar(codigo, out ItemInventario? item))
            {
                motivo = $"El producto '{codigo}' no existe en el inventario local.";
                return false;
            }
            item.Agregar(cantidad);
            return true;
        }
    }

    public bool IntentarReservar(string codigo, int cantidad, out string motivo)
    {
        motivo = "";
        if (cantidad <= 0) { motivo = $"Cantidad inválida para '{codigo}'."; return false; }
        lock (_lock)
        {
            if (!_arbol.IntentarBuscar(codigo, out ItemInventario? item))
            {
                motivo = $"El producto '{codigo}' no existe en esta sede.";
                return false;
            }
            if (!item.Reservar(cantidad))
            {
                motivo = $"Stock insuficiente de '{codigo}' (solicitado {cantidad}, disponible {item.CantidadDisponible}).";
                return false;
            }
            return true;
        }
    }

    public bool ConfirmarReserva(string codigo, int cantidad)
    {
        lock (_lock)
            return _arbol.IntentarBuscar(codigo, out ItemInventario? item) && item.Confirmar(cantidad);
    }

    public bool LiberarReserva(string codigo, int cantidad)
    {
        lock (_lock)
            return _arbol.IntentarBuscar(codigo, out ItemInventario? item) && item.Liberar(cantidad);
    }

    public int ObtenerDisponible(string codigo)
    {
        lock (_lock)
            return _arbol.IntentarBuscar(codigo, out ItemInventario? item) ? item.CantidadDisponible : -1;
    }

    public ItemInventario[] ObtenerSnapshot()
    {
        lock (_lock)
        {
            ItemInventario[] items = _arbol.RecorridoInOrden();
            var copia = new ItemInventario[items.Length];
            for (int i = 0; i < items.Length; i++) copia[i] = Clonar(items[i]);
            return copia;
        }
    }

    public ItemInventario[] ObtenerItems(string[] codigos)
    {
        var res = new ArregloDinamico<ItemInventario>(codigos.Length < 1 ? 1 : codigos.Length);
        lock (_lock)
        {
            for (int i = 0; i < codigos.Length; i++)
                if (_arbol.IntentarBuscar(codigos[i], out ItemInventario? item))
                    res.Agregar(Clonar(item));
        }
        return res.AArreglo();
    }

    private static ItemInventario Clonar(ItemInventario o) => new()
    {
        Codigo = o.Codigo,
        Nombre = o.Nombre,
        Descripcion = o.Descripcion,
        Categoria = o.Categoria,
        PrecioUnitario = o.PrecioUnitario,
        CantidadDisponible = o.CantidadDisponible,
        CantidadReservada = o.CantidadReservada
    };
}
