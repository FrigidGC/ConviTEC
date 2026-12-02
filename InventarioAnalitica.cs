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
/// Resultado del cálculo del Producto Estrella de una sede (mayor ingreso económico generado).
/// </summary>
public sealed class ResumenProductoEstrella
{
    public bool HayDatos { get; set; }
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public int UnidadesVendidas { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal IngresoTotalGenerado { get; set; }

    public string AJson() =>
        new JsonEscritor().AbrirObjeto()
            .Campo("hayDatos", HayDatos)
            .Campo("codigo", Codigo)
            .Campo("nombre", Nombre)
            .Campo("unidadesVendidas", UnidadesVendidas)
            .Campo("precioUnitario", PrecioUnitario)
            .Campo("ingresoTotalGenerado", IngresoTotalGenerado)
            .CerrarObjeto().ToString();
}

/// <summary>
/// Administra el historial local de ventas entregadas por la sede sobre ListaDoblementeEnlazada,
/// calcula ingresos acumulados, Producto Estrella, ranking de Peores Pedidos y persiste ventas.json.
/// </summary>
public sealed class ServicioEstadisticasSede
{
    private const string FormatoFecha = "yyyy-MM-dd HH:mm:ss";

    private sealed class AcumuladoProducto
    {
        public string Codigo = "";
        public string Nombre = "";
        public int Unidades;
        public decimal UltimoPrecioUnitario;
        public decimal IngresoAcumulado;
    }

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

    /// <summary>
    /// Identifica el artículo con mayor ingreso generado en la sede (suma de cantidad * precioUnitario),
    /// agrupando los detalles sobre nuestro propio ArbolAVL en O(log k) por código de producto.
    /// </summary>
    public ResumenProductoEstrella ObtenerProductoEstrella()
    {
        ResumenProductoEstrella[] ranking = ObtenerRankingProductos();
        return ranking.Length > 0 ? ranking[0] : new ResumenProductoEstrella { HayDatos = false };
    }

    /// <summary>
    /// Devuelve todos los productos vendidos por la sede ordenados de mayor a menor ingreso mediante MergeSort.
    /// </summary>
    public ResumenProductoEstrella[] ObtenerRankingProductos()
    {
        var acumulador = new ArbolAVL<AcumuladoProducto>();

        lock (_lock)
        {
            Venta[] ventas = _ventas.AArreglo();
            for (int i = 0; i < ventas.Length; i++)
            {
                DetallePedido[] detalles = ventas[i].Detalles;
                if (detalles == null) continue;

                for (int j = 0; j < detalles.Length; j++)
                {
                    DetallePedido? d = detalles[j];
                    if (d == null || string.IsNullOrWhiteSpace(d.CodigoProducto) || d.Cantidad <= 0)
                        continue;

                    string codigo = d.CodigoProducto.Trim();
                    decimal precio = d.PrecioUnitario < 0m ? 0m : d.PrecioUnitario;
                    decimal subtotal = d.Cantidad * precio;

                    if (acumulador.IntentarBuscar(codigo, out AcumuladoProducto? acc))
                    {
                        acc.Unidades += d.Cantidad;
                        acc.IngresoAcumulado += subtotal;
                        if (!string.IsNullOrWhiteSpace(d.NombreProducto))
                            acc.Nombre = d.NombreProducto.Trim();
                        if (precio > 0m)
                            acc.UltimoPrecioUnitario = precio;
                    }
                    else
                    {
                        acumulador.InsertarOActualizar(codigo, new AcumuladoProducto
                        {
                            Codigo = codigo,
                            Nombre = d.NombreProducto?.Trim() ?? "",
                            Unidades = d.Cantidad,
                            UltimoPrecioUnitario = precio,
                            IngresoAcumulado = subtotal
                        });
                    }
                }
            }
        }

        if (acumulador.EstaVacio) return Array.Empty<ResumenProductoEstrella>();

        AcumuladoProducto[] lista = acumulador.RecorridoInOrden();
        var resumenes = new ResumenProductoEstrella[lista.Length];
        for (int i = 0; i < lista.Length; i++)
        {
            AcumuladoProducto a = lista[i];
            resumenes[i] = new ResumenProductoEstrella
            {
                HayDatos = true,
                Codigo = a.Codigo,
                Nombre = a.Nombre,
                UnidadesVendidas = a.Unidades,
                PrecioUnitario = a.UltimoPrecioUnitario,
                IngresoTotalGenerado = a.IngresoAcumulado
            };
        }

        if (resumenes.Length > 1)
        {
            OrdenadorMergeSort.Ordenar(resumenes, CompararProductoMayorIngreso);
        }

        return resumenes;
    }

    /// <summary>
    /// Retorna las ventas de la sede ordenadas ascendentemente por Rendimiento (MontoTotal / TiempoAcumuladoMin)
    /// mediante MergeSort propio, colocando primero los pedidos menos rentables por minuto de recorrido.
    /// </summary>
    public Venta[] ObtenerPeoresPedidos(int limite = 0)
    {
        Venta[] ventas = ObtenerHistorialVentas();
        if (ventas.Length == 0) return ventas;

        if (ventas.Length > 1)
        {
            OrdenadorMergeSort.Ordenar(ventas, CompararPeorRendimiento);
        }

        if (limite > 0 && limite < ventas.Length)
        {
            var recorte = new Venta[limite];
            Array.Copy(ventas, recorte, limite);
            return recorte;
        }

        return ventas;
    }

    public string ObtenerProductoEstrellaJson()
    {
        ResumenProductoEstrella[] ranking = ObtenerRankingProductos();
        ResumenProductoEstrella top = ranking.Length > 0 ? ranking[0] : new ResumenProductoEstrella { HayDatos = false };

        var w = new JsonEscritor().AbrirObjeto()
            .Campo("hayDatos", top.HayDatos)
            .Campo("codigo", top.Codigo)
            .Campo("nombre", top.Nombre)
            .Campo("unidadesVendidas", top.UnidadesVendidas)
            .Campo("precioUnitario", top.PrecioUnitario)
            .Campo("ingresoTotalGenerado", top.IngresoTotalGenerado)
            .Propiedad("ranking").AbrirArreglo();

        for (int i = 0; i < ranking.Length; i++)
        {
            ResumenProductoEstrella r = ranking[i];
            w.AbrirObjeto()
                .Campo("codigo", r.Codigo)
                .Campo("nombre", r.Nombre)
                .Campo("unidadesVendidas", r.UnidadesVendidas)
                .Campo("precioUnitario", r.PrecioUnitario)
                .Campo("ingresoTotalGenerado", r.IngresoTotalGenerado)
                .CerrarObjeto();
        }

        return w.CerrarArreglo().CerrarObjeto().ToString();
    }

    public string ObtenerResumenVentasJson()
    {
        Venta[] ventas = ObtenerHistorialVentas(masRecientesPrimero: true);
        decimal ingresos = 0m;
        for (int i = 0; i < ventas.Length; i++) ingresos += ventas[i].MontoTotal;

        var w = new JsonEscritor().AbrirObjeto()
            .Campo("ingresosTotalesSede", ingresos)
            .Propiedad("ventas");
        EscribirArregloVentas(w, ventas);
        return w.CerrarObjeto().ToString();
    }

    public string PeoresPedidosAJson(int limite = 0)
    {
        Venta[] peores = ObtenerPeoresPedidos(limite);
        var w = new JsonEscritor();
        EscribirArregloVentas(w, peores);
        return w.ToString();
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
        var w = new JsonEscritor();
        EscribirArregloVentas(w, ventas);
        return w.ToString();
    }

    private static void EscribirArregloVentas(JsonEscritor w, Venta[] ventas)
    {
        w.AbrirArreglo();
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
        w.CerrarArreglo();
    }

    private static int CompararProductoMayorIngreso(ResumenProductoEstrella a, ResumenProductoEstrella b)
    {
        int cmpIngreso = b.IngresoTotalGenerado.CompareTo(a.IngresoTotalGenerado);
        if (cmpIngreso != 0) return cmpIngreso;

        int cmpUnidades = b.UnidadesVendidas.CompareTo(a.UnidadesVendidas);
        if (cmpUnidades != 0) return cmpUnidades;

        return string.Compare(a.Codigo, b.Codigo, StringComparison.OrdinalIgnoreCase);
    }

    private static int CompararPeorRendimiento(Venta a, Venta b)
    {
        int cmpRend = a.Rendimiento.CompareTo(b.Rendimiento);
        if (cmpRend != 0) return cmpRend;

        // A igual rendimiento, es peor el pedido que acumuló más tiempo de vehículo
        int cmpTiempo = b.TiempoAcumuladoMin.CompareTo(a.TiempoAcumuladoMin);
        if (cmpTiempo != 0) return cmpTiempo;

        return a.MontoTotal.CompareTo(b.MontoTotal);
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


/// <summary>
/// Suite de verificación integral del módulo Árbol AVL, Inventario Local, MergeSort y Analítica de Ventas.
/// </summary>
public static class PruebasInventarioAnalitica
{
    public static int Ejecutar()
    {
        int ok = 0, fallos = 0;

        void Verificar(bool condicion, string descripcion)
        {
            if (condicion)
            {
                ok++;
                Console.WriteLine($"  [OK] {descripcion}");
            }
            else
            {
                fallos++;
                Console.WriteLine($"  [FALLO] {descripcion}");
            }
        }

        Console.WriteLine("\n=== 1. Árbol AVL autobalanceado (rotaciones, borrado y filtros) ===");
        var avl = new ArbolAVL<int>();
        for (int i = 1; i <= 63; i++) avl.InsertarOActualizar($"P{i:D3}", i);
        Verificar(avl.Cantidad == 63 && avl.Altura <= 7 && avl.EstaBalanceado(), "63 códigos secuenciales mantienen altura O(log n) y balance AVL");

        for (int i = 2; i <= 40; i += 2) avl.Eliminar($"P{i:D3}");
        Verificar(avl.Cantidad == 43 && avl.EstaBalanceado(), "Eliminaciones múltiples preservan invariante AVL");
        Verificar(avl.Filtrar(v => v > 50).Length == 13, "Filtrado en in-orden sin LINQ");

        Console.WriteLine("\n=== 2. InventarioLocal (reservas transaccionales por pedido y JSON) ===");
        var inv = new InventarioLocal();
        inv.IncorporarStock(new Producto { Codigo = "P001", Nombre = "Café Britt 340g", Categoria = "Bebidas", PrecioUnitario = 4500 }, 5);
        inv.IncorporarStock(new Producto { Codigo = "P002", Nombre = "Galletas Pozuelo", Categoria = "Snacks", PrecioUnitario = 1500 }, 12);

        int apartadas = inv.ReservarDisponibleParaPedido("PED-SJO-01", "P001", 8);
        Verificar(apartadas == 5 && inv.ObtenerDisponible("P001") == 0, "Reserva parcial consume las 5 unidades locales disponibles");
        Verificar(inv.LiberarReservaPedido("PED-SJO-01") && inv.ObtenerDisponible("P001") == 5, "Rollback por pedido restaura existencias locales");

        inv.ReservarDisponibleParaPedido("PED-SJO-02", "P001", 3);
        Verificar(inv.ConfirmarReservaPedido("PED-SJO-02") && inv.ObtenerDisponible("P001") == 2, "Confirmación por pedido descuenta definitivamente");

        var invCopia = new InventarioLocal();
        invCopia.CargarDesdeJson(inv.AJson());
        Verificar(invCopia.CantidadProductos == 2 && invCopia.ObtenerDisponible("P001") == 2, "Ida y vuelta JSON de inventario.json");

        Console.WriteLine("\n=== 3. Producto Estrella y Peores Pedidos (MergeSort propio) ===");
        var stats = new ServicioEstadisticasSede("SJO");
        Verificar(!stats.ObtenerProductoEstrella().HayDatos && stats.ObtenerPeoresPedidos().Length == 0, "Estado inicial vacío seguro");

        // Escenario oficial: Pedidos en Heredia (20 min) y Cartago (20 + 65 = 85 min acumulados)
        stats.RegistrarVentaEntregada(new Pedido
        {
            IdPedido = "PED-SJO-0001",
            DestinoEntrega = "Heredia",
            Detalles = new[]
            {
                new DetallePedido { CodigoProducto = "P001", NombreProducto = "Café Britt 340g", Cantidad = 2, PrecioUnitario = 5000, SedeProveedora = "SJO" }
            }
        }, 20); // Monto 10000 / 20 min = 500 ₡/min

        stats.RegistrarVentaEntregada(new Pedido
        {
            IdPedido = "PED-SJO-0002",
            DestinoEntrega = "Heredia",
            Detalles = new[]
            {
                new DetallePedido { CodigoProducto = "P002", NombreProducto = "Galletas Pozuelo", Cantidad = 4, PrecioUnitario = 1500, SedeProveedora = "SJO" }
            }
        }, 20); // Monto 6000 / 20 min = 300 ₡/min

        stats.RegistrarVentaEntregada(new Pedido
        {
            IdPedido = "PED-SJO-0003",
            DestinoEntrega = "Cartago",
            Detalles = new[]
            {
                new DetallePedido { CodigoProducto = "P001", NombreProducto = "Café Britt 340g", Cantidad = 2, PrecioUnitario = 5000, SedeProveedora = "SJO" },
                new DetallePedido { CodigoProducto = "P003", NombreProducto = "Arroz Tío Pelón", Cantidad = 2, PrecioUnitario = 3500, SedeProveedora = "ALA" }
            }
        }, 85); // Monto 17000 / 85 min = 200 ₡/min

        ResumenProductoEstrella estrella = stats.ObtenerProductoEstrella();
        // P001 vendió 4 unidades * 5000 = 20000; P003 = 7000; P002 = 6000
        Verificar(estrella.HayDatos && estrella.Codigo == "P001" && estrella.UnidadesVendidas == 4 && estrella.IngresoTotalGenerado == 20000m,
            $"Producto Estrella correcto: {estrella.Codigo} ({estrella.UnidadesVendidas} uds, ₡{estrella.IngresoTotalGenerado})");

        Venta[] peores = stats.ObtenerPeoresPedidos();
        Verificar(peores.Length == 3 &&
                  peores[0].IdPedido == "PED-SJO-0003" && peores[0].Rendimiento == 200m &&
                  peores[1].IdPedido == "PED-SJO-0002" && peores[1].Rendimiento == 300m &&
                  peores[2].IdPedido == "PED-SJO-0001" && peores[2].Rendimiento == 500m,
            $"Ranking Peores Pedidos ordenado ascendentemente con MergeSort ({peores[0].Rendimiento}, {peores[1].Rendimiento}, {peores[2].Rendimiento} ₡/min)");

        Verificar(JsonNodo.IntentarParsear(estrella.AJson(), out var jEstrella) && jEstrella.Cadena("codigo") == "P001",
            "Contrato JSON de /api/estadisticas/producto-estrella válido");
        Verificar(JsonNodo.IntentarParsear(stats.ObtenerResumenVentasJson(), out var jVentas) && jVentas.Decimal("ingresosTotalesSede") == 33000m,
            "Contrato JSON de /api/estadisticas/ventas válido");

        Console.WriteLine($"\nRESULTADO INVENTARIO Y ANALÍTICA: {ok}/{ok + fallos} verificaciones correctas.");
        return fallos == 0 ? 0 : 1;
    }
}
