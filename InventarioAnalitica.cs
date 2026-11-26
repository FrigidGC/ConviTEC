using System;
using System.Globalization;
using System.IO;

namespace ConviTEC;

/// <summary>
/// Algoritmo de ordenamiento MergeSort recursivo y estable en O(n log n) sobre arreglos nativos,
/// implementado desde cero sin Array.Sort() ni LINQ.
/// </summary>
public static class OrdenadorMergeSort
{
    public static void Ordenar<T>(T[] arreglo, Func<T, T, int> comparador)
    {
        if (arreglo == null) throw new ArgumentNullException(nameof(arreglo));
        if (comparador == null) throw new ArgumentNullException(nameof(comparador));
        if (arreglo.Length <= 1) return;

        var auxiliar = new T[arreglo.Length];
        OrdenarRango(arreglo, auxiliar, 0, arreglo.Length - 1, comparador);
    }

    public static T[] OrdenarCopia<T>(T[] origen, Func<T, T, int> comparador)
    {
        if (origen == null) throw new ArgumentNullException(nameof(origen));
        if (comparador == null) throw new ArgumentNullException(nameof(comparador));
        if (origen.Length == 0) return Array.Empty<T>();

        var copia = new T[origen.Length];
        Array.Copy(origen, copia, origen.Length);
        if (copia.Length > 1)
        {
            var auxiliar = new T[copia.Length];
            OrdenarRango(copia, auxiliar, 0, copia.Length - 1, comparador);
        }
        return copia;
    }

    private static void OrdenarRango<T>(T[] arr, T[] aux, int izq, int der, Func<T, T, int> comparador)
    {
        if (izq >= der) return;

        int medio = izq + (der - izq) / 2;
        OrdenarRango(arr, aux, izq, medio, comparador);
        OrdenarRango(arr, aux, medio + 1, der, comparador);

        // Si el mayor de la mitad izquierda ya es menor o igual al menor de la derecha, ya está ordenado
        if (comparador(arr[medio], arr[medio + 1]) <= 0) return;

        Mezclar(arr, aux, izq, medio, der, comparador);
    }

    private static void Mezclar<T>(T[] arr, T[] aux, int izq, int medio, int der, Func<T, T, int> comparador)
    {
        int longitud = der - izq + 1;
        Array.Copy(arr, izq, aux, izq, longitud);

        int i = izq;
        int j = medio + 1;
        int k = izq;

        while (i <= medio && j <= der)
        {
            // <= 0 preserva la estabilidad cuando ambos elementos son equivalentes
            if (comparador(aux[i], aux[j]) <= 0)
                arr[k++] = aux[i++];
            else
                arr[k++] = aux[j++];
        }

        while (i <= medio)
            arr[k++] = aux[i++];

        while (j <= der)
            arr[k++] = aux[j++];
    }
}

/// <summary>
/// Administra el historial local de ventas entregadas por la sede sobre ListaDoblementeEnlazada,
/// calcula ingresos acumulados y persiste ventas.json sin colecciones ni serializadores externos.
/// </summary>
public sealed class ServicioEstadisticasSede
{
    private const string FormatoFecha = "yyyy-MM-dd HH:mm:ss";

    private readonly string _codigoSede;
    private readonly ListaDoblementeEnlazada<Venta> _ventas = new();
    private readonly object _lock = new();
    private int _consecutivo;

    public ServicioEstadisticasSede(string codigoSede)
    {
        if (string.IsNullOrWhiteSpace(codigoSede))
            throw new ArgumentException("El código de sede es obligatorio.");
        _codigoSede = codigoSede.Trim().ToUpperInvariant();
    }

    public string CodigoSede => _codigoSede;
    public string? RutaArchivoPersistencia { get; set; }
    public int CantidadVentas { get { lock (_lock) return _ventas.Cantidad; } }

    /// <summary>
    /// Convierte un pedido entregado durante el recorrido de distribución en un registro oficial de Venta
    /// usando el tiempo acumulado del vehículo desde que salió de la sede.
    /// </summary>
    public Venta RegistrarVentaEntregada(Pedido pedido, int tiempoAcumuladoMin, DateTime? fechaEntrega = null)
    {
        if (pedido == null) throw new ArgumentNullException(nameof(pedido));
        if (tiempoAcumuladoMin <= 0)
            throw new ArgumentException("El tiempo acumulado de traslado debe ser mayor a cero.");

        if (pedido.MontoTotal <= 0m)
            pedido.RecalcularTotal();

        Venta clonSalida;
        lock (_lock)
        {
            var venta = new Venta
            {
                IdVenta = $"VEN-{_codigoSede}-{++_consecutivo:D4}",
                IdPedido = pedido.IdPedido ?? "",
                FechaEntrega = fechaEntrega ?? DateTime.Now,
                Sede = _codigoSede,
                DestinoEntrega = pedido.DestinoEntrega ?? "",
                MontoTotal = pedido.MontoTotal,
                TiempoAcumuladoMin = tiempoAcumuladoMin,
                Detalles = ClonarDetalles(pedido.Detalles)
            };
            venta.CalcularRendimiento();

            pedido.Estado = EstadoPedido.Entregado;
            pedido.TiempoTrasladoMin = tiempoAcumuladoMin;

            _ventas.AgregarFinal(venta);
            clonSalida = ClonarVenta(venta);
        }

        PersistirSiConfigurado();
        return clonSalida;
    }

    public void RegistrarVenta(Venta venta)
    {
        if (venta == null) throw new ArgumentNullException(nameof(venta));

        lock (_lock)
        {
            Venta copia = ClonarVenta(venta);
            if (string.IsNullOrWhiteSpace(copia.Sede))
                copia.Sede = _codigoSede;
            if (string.IsNullOrWhiteSpace(copia.IdVenta))
                copia.IdVenta = $"VEN-{_codigoSede}-{++_consecutivo:D4}";
            else
                ActualizarConsecutivoDesdeId(copia.IdVenta);

            if (copia.MontoTotal <= 0m && copia.Detalles.Length > 0)
            {
                decimal suma = 0m;
                for (int i = 0; i < copia.Detalles.Length; i++)
                    if (copia.Detalles[i] != null) suma += copia.Detalles[i].Subtotal;
                copia.MontoTotal = suma;
            }

            if (copia.Rendimiento <= 0m && copia.TiempoAcumuladoMin > 0)
                copia.CalcularRendimiento();

            _ventas.AgregarFinal(copia);
        }

        PersistirSiConfigurado();
    }

    public bool IntentarObtenerVenta(string idVenta, out Venta venta)
    {
        if (!string.IsNullOrWhiteSpace(idVenta))
        {
            string buscado = idVenta.Trim();
            lock (_lock)
            {
                Venta? hallada = _ventas.Buscar(v => string.Equals(v.IdVenta, buscado, StringComparison.OrdinalIgnoreCase));
                if (hallada != null)
                {
                    venta = ClonarVenta(hallada);
                    return true;
                }
            }
        }
        venta = new Venta();
        return false;
    }

    public Venta[] ObtenerHistorialVentas(bool masRecientesPrimero = false)
    {
        Venta[] copia;
        lock (_lock)
        {
            Venta[] intern = _ventas.AArreglo();
            if (intern.Length == 0) return Array.Empty<Venta>();
            copia = new Venta[intern.Length];
            for (int i = 0; i < intern.Length; i++) copia[i] = ClonarVenta(intern[i]);
        }

        if (masRecientesPrimero && copia.Length > 1)
        {
            OrdenadorMergeSort.Ordenar(copia, (a, b) => b.FechaEntrega.CompareTo(a.FechaEntrega));
        }
        return copia;
    }

    public decimal ObtenerIngresosTotales()
    {
        lock (_lock)
        {
            Venta[] todas = _ventas.AArreglo();
            decimal total = 0m;
            for (int i = 0; i < todas.Length; i++)
                total += todas[i].MontoTotal;
            return total;
        }
    }

    public void Limpiar()
    {
        lock (_lock)
        {
            _ventas.Limpiar();
            _consecutivo = 0;
        }
    }

    public string AJson()
    {
        Venta[] ventas = ObtenerHistorialVentas();
        var w = new JsonEscritor().AbrirArreglo();

        for (int i = 0; i < ventas.Length; i++)
        {
            Venta v = ventas[i];
            w.AbrirObjeto()
                .Campo("idVenta", v.IdVenta)
                .Campo("idPedido", v.IdPedido)
                .Campo("fechaEntrega", v.FechaEntrega.ToString(FormatoFecha, CultureInfo.InvariantCulture))
                .Campo("sede", v.Sede)
                .Campo("destinoEntrega", v.DestinoEntrega)
                .Campo("montoTotal", v.MontoTotal)
                .Campo("tiempoTrasladoAcumuladoMin", v.TiempoAcumuladoMin)
                .Campo("rendimiento", v.Rendimiento)
                .Propiedad("detalles").AbrirArreglo();

            for (int j = 0; j < v.Detalles.Length; j++)
            {
                DetallePedido d = v.Detalles[j];
                if (d == null) continue;
                w.AbrirObjeto()
                    .Campo("codigoProducto", d.CodigoProducto)
                    .Campo("nombreProducto", d.NombreProducto)
                    .Campo("cantidad", d.Cantidad)
                    .Campo("precioUnitario", d.PrecioUnitario)
                    .Campo("sedeProveedora", d.SedeProveedora)
                    .CerrarObjeto();
            }

            w.CerrarArreglo().CerrarObjeto();
        }

        return w.CerrarArreglo().ToString();
    }

    public int CargarDesdeJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            Limpiar();
            return 0;
        }

        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Arreglo)
            throw new FormatException("El contenido de ventas.json no es un arreglo JSON válido.");

        JsonNodo[] nodos = raiz.Elementos;
        int cargadas = 0;

        lock (_lock)
        {
            _ventas.Limpiar();
            _consecutivo = 0;

            for (int i = 0; i < nodos.Length; i++)
            {
                JsonNodo n = nodos[i];
                if (n.Tipo != TipoJson.Objeto) continue;

                JsonNodo[] detNodos = n.Arreglo("detalles");
                var detalles = new DetallePedido[detNodos.Length];
                for (int j = 0; j < detNodos.Length; j++)
                {
                    JsonNodo dn = detNodos[j];
                    detalles[j] = new DetallePedido
                    {
                        CodigoProducto = dn.Cadena("codigoProducto").Trim(),
                        NombreProducto = dn.Cadena("nombreProducto").Trim(),
                        Cantidad = dn.Entero("cantidad"),
                        PrecioUnitario = dn.Decimal("precioUnitario"),
                        SedeProveedora = dn.Cadena("sedeProveedora").Trim().ToUpperInvariant()
                    };
                }

                string txtFecha = n.Cadena("fechaEntrega");
                if (!DateTime.TryParseExact(txtFecha, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha) &&
                    !DateTime.TryParse(txtFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha))
                {
                    fecha = DateTime.Now;
                }

                int tiempoAcum = n.Entero("tiempoTrasladoAcumuladoMin", -1);
                if (tiempoAcum < 0) tiempoAcum = n.Entero("tiempoAcumuladoMin", 0);

                var venta = new Venta
                {
                    IdVenta = n.Cadena("idVenta").Trim(),
                    IdPedido = n.Cadena("idPedido").Trim(),
                    FechaEntrega = fecha,
                    Sede = n.Cadena("sede", _codigoSede).Trim().ToUpperInvariant(),
                    DestinoEntrega = n.Cadena("destinoEntrega").Trim(),
                    MontoTotal = n.Decimal("montoTotal"),
                    TiempoAcumuladoMin = tiempoAcum,
                    Rendimiento = n.Decimal("rendimiento"),
                    Detalles = detalles
                };

                if (string.IsNullOrWhiteSpace(venta.IdVenta))
                    venta.IdVenta = $"VEN-{_codigoSede}-{++_consecutivo:D4}";
                else
                    ActualizarConsecutivoDesdeId(venta.IdVenta);

                if (venta.Rendimiento <= 0m && venta.TiempoAcumuladoMin > 0)
                    venta.CalcularRendimiento();

                _ventas.AgregarFinal(venta);
                cargadas++;
            }
        }

        return cargadas;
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

    private void PersistirSiConfigurado()
    {
        string? ruta = RutaArchivoPersistencia;
        if (!string.IsNullOrWhiteSpace(ruta))
        {
            try { GuardarEnArchivo(ruta); }
            catch { }
        }
    }

    private void ActualizarConsecutivoDesdeId(string idVenta)
    {
        int guion = idVenta.LastIndexOf('-');
        if (guion >= 0 && guion + 1 < idVenta.Length &&
            int.TryParse(idVenta.Substring(guion + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) &&
            num > _consecutivo)
        {
            _consecutivo = num;
        }
    }

    private static Venta ClonarVenta(Venta o) => new()
    {
        IdVenta = o.IdVenta,
        IdPedido = o.IdPedido,
        FechaEntrega = o.FechaEntrega,
        Sede = o.Sede,
        DestinoEntrega = o.DestinoEntrega,
        MontoTotal = o.MontoTotal,
        TiempoAcumuladoMin = o.TiempoAcumuladoMin,
        Rendimiento = o.Rendimiento,
        Detalles = ClonarDetalles(o.Detalles)
    };

    private static DetallePedido[] ClonarDetalles(DetallePedido[]? origen)
    {
        if (origen == null || origen.Length == 0) return Array.Empty<DetallePedido>();
        var res = new ArregloDinamico<DetallePedido>(origen.Length);
        for (int i = 0; i < origen.Length; i++)
        {
            DetallePedido? d = origen[i];
            if (d == null) continue;
            res.Agregar(new DetallePedido
            {
                CodigoProducto = d.CodigoProducto,
                NombreProducto = d.NombreProducto,
                Cantidad = d.Cantidad,
                PrecioUnitario = d.PrecioUnitario,
                SedeProveedora = d.SedeProveedora
            });
        }
        return res.AArreglo();
    }
}
