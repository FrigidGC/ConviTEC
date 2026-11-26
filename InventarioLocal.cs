using System;
using System.IO;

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
    private sealed class LineaReservada
    {
        public string Codigo = "";
        public int Cantidad;
    }

    private sealed class ReservaPedidoActiva
    {
        public string IdReserva = "";
        public readonly ArregloDinamico<LineaReservada> Lineas = new(4);
    }

    private readonly ArbolAVL<ItemInventario> _arbol = new();
    private readonly ArregloDinamico<ReservaPedidoActiva> _reservasPedidos = new(8);
    private readonly object _lock = new();

    public string? RutaArchivoPersistencia { get; set; }
    public event Action? AlCambiarInventario;

    public int CantidadProductos { get { lock (_lock) return _arbol.Cantidad; } }
    public int ReservasPedidosActivas { get { lock (_lock) return _reservasPedidos.Cantidad; } }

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
            }
            else
            {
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
        NotificarYPersistir();
    }

    /// <summary>Incorpora unidades creando el producto si no existe o actualizando sus datos si ya estaba en catálogo.</summary>
    public ItemInventario IncorporarStock(Producto datos, int cantidad)
    {
        if (datos == null) throw new ArgumentNullException(nameof(datos));
        if (string.IsNullOrWhiteSpace(datos.Codigo)) throw new ArgumentException("El código del producto es obligatorio.");
        if (cantidad <= 0) throw new ArgumentException("La cantidad a incorporar debe ser mayor a cero.");

        ItemInventario resultado;
        lock (_lock)
        {
            string codigo = datos.Codigo.Trim();
            if (_arbol.IntentarBuscar(codigo, out ItemInventario? existente))
            {
                existente.Agregar(cantidad);
                if (!string.IsNullOrWhiteSpace(datos.Nombre)) existente.Nombre = datos.Nombre.Trim();
                if (!string.IsNullOrWhiteSpace(datos.Descripcion)) existente.Descripcion = datos.Descripcion.Trim();
                if (!string.IsNullOrWhiteSpace(datos.Categoria)) existente.Categoria = datos.Categoria.Trim();
                if (datos.PrecioUnitario > 0m) existente.PrecioUnitario = datos.PrecioUnitario;
                resultado = Clonar(existente);
            }
            else
            {
                var nuevo = new ItemInventario
                {
                    Codigo = codigo,
                    Nombre = datos.Nombre?.Trim() ?? "",
                    Descripcion = datos.Descripcion?.Trim() ?? "",
                    Categoria = datos.Categoria?.Trim() ?? "",
                    PrecioUnitario = datos.PrecioUnitario < 0m ? 0m : datos.PrecioUnitario,
                    CantidadDisponible = cantidad
                };
                _arbol.InsertarOActualizar(codigo, nuevo);
                resultado = Clonar(nuevo);
            }
        }

        NotificarYPersistir();
        return resultado;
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
        }
        NotificarYPersistir();
        return true;
    }

    public bool EliminarProducto(string codigo, out string motivo)
    {
        motivo = "";
        if (string.IsNullOrWhiteSpace(codigo)) { motivo = "El código es obligatorio."; return false; }

        lock (_lock)
        {
            if (!_arbol.IntentarBuscar(codigo, out ItemInventario? item))
            {
                motivo = $"El producto '{codigo}' no existe en el inventario local.";
                return false;
            }
            if (item.CantidadReservada > 0)
            {
                motivo = $"No se puede eliminar '{codigo}' porque tiene {item.CantidadReservada} unidades reservadas.";
                return false;
            }
            _arbol.Eliminar(codigo);
        }
        NotificarYPersistir();
        return true;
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
        bool ok;
        lock (_lock)
            ok = _arbol.IntentarBuscar(codigo, out ItemInventario? item) && item.Confirmar(cantidad);
        if (ok) NotificarYPersistir();
        return ok;
    }

    public bool LiberarReserva(string codigo, int cantidad)
    {
        lock (_lock)
            return _arbol.IntentarBuscar(codigo, out ItemInventario? item) && item.Liberar(cantidad);
    }

    /// <summary>
    /// Consume primero el stock local disponible hasta cubrir cantidadDeseada (parcial o total)
    /// y deja el bloqueo asociado a idReserva para posterior confirmación o rollback.
    /// </summary>
    public int ReservarDisponibleParaPedido(string idReserva, string codigo, int cantidadDeseada)
    {
        if (string.IsNullOrWhiteSpace(idReserva)) throw new ArgumentException("El identificador de reserva es obligatorio.");
        if (string.IsNullOrWhiteSpace(codigo) || cantidadDeseada <= 0) return 0;

        string id = idReserva.Trim();
        lock (_lock)
        {
            if (!_arbol.IntentarBuscar(codigo, out ItemInventario? item) || item.CantidadDisponible <= 0)
                return 0;

            int tomar = cantidadDeseada <= item.CantidadDisponible ? cantidadDeseada : item.CantidadDisponible;
            if (!item.Reservar(tomar)) return 0;

            RegistrarLineaEnReservaSinLock(id, item.Codigo, tomar);
            return tomar;
        }
    }

    /// <summary>Reserva de forma atómica (todo o nada) un lote completo de productos bajo un idReserva.</summary>
    public bool IntentarReservarPedidoCompleto(string idReserva, DetallePedido[] detalles, out string motivo)
    {
        motivo = "";
        if (string.IsNullOrWhiteSpace(idReserva)) { motivo = "El identificador de reserva es obligatorio."; return false; }
        if (detalles == null || detalles.Length == 0) { motivo = "El pedido no contiene productos."; return false; }

        string id = idReserva.Trim();
        lock (_lock)
        {
            var apartados = new ArregloDinamico<LineaReservada>(detalles.Length);

            for (int i = 0; i < detalles.Length; i++)
            {
                DetallePedido? d = detalles[i];
                if (d == null || string.IsNullOrWhiteSpace(d.CodigoProducto) || d.Cantidad <= 0)
                {
                    RevertirLineasSinLock(apartados);
                    motivo = "Detalle de producto inválido en la reserva.";
                    return false;
                }

                if (!_arbol.IntentarBuscar(d.CodigoProducto, out ItemInventario? item))
                {
                    RevertirLineasSinLock(apartados);
                    motivo = $"El producto '{d.CodigoProducto}' no existe en esta sede.";
                    return false;
                }

                if (!item.Reservar(d.Cantidad))
                {
                    RevertirLineasSinLock(apartados);
                    motivo = $"Stock insuficiente de '{item.Codigo}' (solicitado {d.Cantidad}, disponible {item.CantidadDisponible}).";
                    return false;
                }

                apartados.Agregar(new LineaReservada { Codigo = item.Codigo, Cantidad = d.Cantidad });
            }

            for (int i = 0; i < apartados.Cantidad; i++)
                RegistrarLineaEnReservaSinLock(id, apartados[i].Codigo, apartados[i].Cantidad);

            return true;
        }
    }

    public bool ConfirmarReservaPedido(string idReserva)
    {
        if (string.IsNullOrWhiteSpace(idReserva)) return false;
        string id = idReserva.Trim();
        bool confirmada = false;

        lock (_lock)
        {
            int idx = BuscarIndiceReservaSinLock(id);
            if (idx >= 0)
            {
                ReservaPedidoActiva r = _reservasPedidos[idx];
                for (int i = 0; i < r.Lineas.Cantidad; i++)
                {
                    LineaReservada l = r.Lineas[i];
                    if (_arbol.IntentarBuscar(l.Codigo, out ItemInventario? item))
                        item.Confirmar(l.Cantidad);
                }
                _reservasPedidos.QuitarEn(idx);
                confirmada = true;
            }
        }

        if (confirmada) NotificarYPersistir();
        return confirmada;
    }

    public bool LiberarReservaPedido(string idReserva)
    {
        if (string.IsNullOrWhiteSpace(idReserva)) return false;
        string id = idReserva.Trim();

        lock (_lock)
        {
            int idx = BuscarIndiceReservaSinLock(id);
            if (idx < 0) return false;

            ReservaPedidoActiva r = _reservasPedidos[idx];
            RevertirLineasSinLock(r.Lineas);
            _reservasPedidos.QuitarEn(idx);
            return true;
        }
    }

    public int ObtenerDisponible(string codigo)
    {
        lock (_lock)
            return _arbol.IntentarBuscar(codigo, out ItemInventario? item) ? item.CantidadDisponible : -1;
    }

    public bool IntentarObtenerProducto(string codigo, out ItemInventario producto)
    {
        lock (_lock)
        {
            if (_arbol.IntentarBuscar(codigo, out ItemInventario? item))
            {
                producto = Clonar(item);
                return true;
            }
        }
        producto = new ItemInventario();
        return false;
    }

    public ItemInventario[] FiltrarPorCategoria(string categoria)
    {
        if (string.IsNullOrWhiteSpace(categoria)) return ObtenerSnapshot();
        string buscada = categoria.Trim();

        lock (_lock)
        {
            ItemInventario[] filtrados = _arbol.Filtrar(
                p => string.Equals(p.Categoria, buscada, StringComparison.OrdinalIgnoreCase));
            return ClonarArreglo(filtrados);
        }
    }

    public ItemInventario[] ObtenerDisponibles()
    {
        lock (_lock)
        {
            ItemInventario[] disponibles = _arbol.Filtrar(p => p.CantidadDisponible > 0);
            return ClonarArreglo(disponibles);
        }
    }

    public ItemInventario[] ObtenerSnapshot()
    {
        lock (_lock)
            return ClonarArreglo(_arbol.RecorridoInOrden());
    }

    public ItemInventario[] ObtenerItems(string[] codigos)
    {
        if (codigos == null || codigos.Length == 0) return Array.Empty<ItemInventario>();
        var res = new ArregloDinamico<ItemInventario>(codigos.Length);
        lock (_lock)
        {
            for (int i = 0; i < codigos.Length; i++)
                if (_arbol.IntentarBuscar(codigos[i], out ItemInventario? item))
                    res.Agregar(Clonar(item));
        }
        return res.AArreglo();
    }

    public string AJson()
    {
        ItemInventario[] items = ObtenerSnapshot();
        var w = new JsonEscritor().AbrirArreglo();
        for (int i = 0; i < items.Length; i++)
        {
            ItemInventario it = items[i];
            w.AbrirObjeto()
                .Campo("codigo", it.Codigo)
                .Campo("nombre", it.Nombre)
                .Campo("descripcion", it.Descripcion)
                .Campo("categoria", it.Categoria)
                .Campo("precioUnitario", it.PrecioUnitario)
                .Campo("cantidadDisponible", it.CantidadDisponible)
                .CerrarObjeto();
        }
        return w.CerrarArreglo().ToString();
    }

    public int CargarDesdeJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            lock (_lock)
            {
                _arbol.Limpiar();
                _reservasPedidos.Limpiar();
            }
            return 0;
        }

        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Arreglo)
            throw new FormatException("El contenido de inventario.json no es un arreglo JSON válido.");

        JsonNodo[] elementos = raiz.Elementos;
        int cargados = 0;

        lock (_lock)
        {
            _arbol.Limpiar();
            _reservasPedidos.Limpiar();

            for (int i = 0; i < elementos.Length; i++)
            {
                JsonNodo n = elementos[i];
                if (n.Tipo != TipoJson.Objeto) continue;

                string codigo = n.Cadena("codigo").Trim();
                if (string.IsNullOrWhiteSpace(codigo)) continue;

                int disp = n.Entero("cantidadDisponible");
                decimal precio = n.Decimal("precioUnitario");

                _arbol.InsertarOActualizar(codigo, new ItemInventario
                {
                    Codigo = codigo,
                    Nombre = n.Cadena("nombre").Trim(),
                    Descripcion = n.Cadena("descripcion").Trim(),
                    Categoria = n.Cadena("categoria").Trim(),
                    PrecioUnitario = precio < 0m ? 0m : precio,
                    CantidadDisponible = disp < 0 ? 0 : disp
                });
                cargados++;
            }
        }
        return cargados;
    }

    public void GuardarEnArchivo(string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo))
            throw new ArgumentException("La ruta del archivo es obligatoria.");

        string? dir = Path.GetDirectoryName(rutaArchivo);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(rutaArchivo, AJson());
    }

    public int CargarDesdeArchivo(string rutaArchivo)
    {
        if (string.IsNullOrWhiteSpace(rutaArchivo) || !File.Exists(rutaArchivo))
            return 0;
        return CargarDesdeJson(File.ReadAllText(rutaArchivo));
    }

    private void NotificarYPersistir()
    {
        string? ruta = RutaArchivoPersistencia;
        if (!string.IsNullOrWhiteSpace(ruta))
        {
            try { GuardarEnArchivo(ruta); }
            catch { }
        }

        var manejador = AlCambiarInventario;
        if (manejador != null)
        {
            try { manejador(); }
            catch { }
        }
    }

    private int BuscarIndiceReservaSinLock(string idReserva) =>
        _reservasPedidos.IndiceDe(r => string.Equals(r.IdReserva, idReserva, StringComparison.OrdinalIgnoreCase));

    private void RegistrarLineaEnReservaSinLock(string idReserva, string codigo, int cantidad)
    {
        int idx = BuscarIndiceReservaSinLock(idReserva);
        ReservaPedidoActiva reserva;
        if (idx >= 0)
        {
            reserva = _reservasPedidos[idx];
        }
        else
        {
            reserva = new ReservaPedidoActiva { IdReserva = idReserva };
            _reservasPedidos.Agregar(reserva);
        }

        int idxLinea = reserva.Lineas.IndiceDe(l => string.Equals(l.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
        if (idxLinea >= 0)
            reserva.Lineas[idxLinea].Cantidad += cantidad;
        else
            reserva.Lineas.Agregar(new LineaReservada { Codigo = codigo, Cantidad = cantidad });
    }

    private void RevertirLineasSinLock(ArregloDinamico<LineaReservada> lineas)
    {
        for (int i = 0; i < lineas.Cantidad; i++)
        {
            LineaReservada l = lineas[i];
            if (_arbol.IntentarBuscar(l.Codigo, out ItemInventario? item))
                item.Liberar(l.Cantidad);
        }
    }

    private static ItemInventario[] ClonarArreglo(ItemInventario[] origen)
    {
        if (origen.Length == 0) return Array.Empty<ItemInventario>();
        var copia = new ItemInventario[origen.Length];
        for (int i = 0; i < origen.Length; i++) copia[i] = Clonar(origen[i]);
        return copia;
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
