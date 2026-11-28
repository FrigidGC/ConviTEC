using System;

namespace ConviTEC;

public sealed class EntradaCatalogo
{
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Descripcion { get; set; } = "";
    public string Categoria { get; set; } = "";
    public decimal PrecioUnitario { get; set; }

    /// <summary>Disponibilidad por sede, alineada con TopologiaRabbit.ObtenerCodigosSedes(). -1 = sin información.</summary>
    public int[] DisponiblePorSede { get; set; } = Array.Empty<int>();

    public int DisponibleTotal
    {
        get
        {
            int total = 0;
            for (int i = 0; i < DisponiblePorSede.Length; i++)
                if (DisponiblePorSede[i] > 0) total += DisponiblePorSede[i];
            return total;
        }
    }
}

/// <summary>
/// Copia local del inventario de las OTRAS sedes, alimentada exclusivamente por mensajes SYNC_INVENTARIO.
/// Estructura: AVL por código de producto (consulta O(log n) y recorrido ordenado para el catálogo).
/// Cada sede tiene una secuencia monotónica: un mensaje con secuencia menor o igual a la ya vista se descarta
/// (protege contra mensajes desordenados o repetidos).
/// </summary>
public sealed class CatalogoGlobal
{
    private readonly string[] _sedes;
    private readonly int _indiceLocal;
    private readonly long[] _secuencias;
    private readonly ArbolAVL<EntradaCatalogo> _remoto = new();
    private readonly object _lock = new();

    public CatalogoGlobal(string sedeLocal)
    {
        _sedes = TopologiaRabbit.ObtenerCodigosSedes();
        _secuencias = new long[_sedes.Length];
        _indiceLocal = IndiceSede(sedeLocal);
        if (_indiceLocal < 0) throw new ArgumentException($"Sede desconocida: '{sedeLocal}'.");
    }

    public string[] Sedes => (string[])_sedes.Clone();

    public int IndiceSede(string? sede)
    {
        if (string.IsNullOrWhiteSpace(sede)) return -1;
        string s = sede.Trim();
        for (int i = 0; i < _sedes.Length; i++)
            if (string.Equals(_sedes[i], s, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>True si ya se recibió al menos un snapshot/delta de esa sede.</summary>
    public bool SedeSincronizada(string sede)
    {
        int s = IndiceSede(sede);
        if (s < 0) return false;
        lock (_lock) return _secuencias[s] > 0;
    }

    /// <summary>Aplica un SYNC_INVENTARIO de una sede remota. Devuelve false si se descartó por obsoleto o inválido.</summary>
    public bool AplicarSync(string sedeOrigen, PayloadSync sync)
    {
        int s = IndiceSede(sedeOrigen);
        if (s < 0 || s == _indiceLocal) return false;

        lock (_lock)
        {
            if (sync.Secuencia <= _secuencias[s]) return false;
            _secuencias[s] = sync.Secuencia;

            if (sync.Modo == ModosSync.Snapshot)
            {
                EntradaCatalogo[] todas = _remoto.RecorridoInOrden();
                for (int i = 0; i < todas.Length; i++) todas[i].DisponiblePorSede[s] = -1;
            }

            for (int i = 0; i < sync.Items.Length; i++)
            {
                ItemSync it = sync.Items[i];
                if (string.IsNullOrWhiteSpace(it.Codigo)) continue;

                if (!_remoto.IntentarBuscar(it.Codigo, out EntradaCatalogo? entrada))
                {
                    entrada = NuevaEntrada(it.Codigo);
                    _remoto.InsertarOActualizar(it.Codigo, entrada);
                }
                entrada.Nombre = it.Nombre;
                entrada.Descripcion = it.Descripcion;
                entrada.Categoria = it.Categoria;
                entrada.PrecioUnitario = it.Precio;
                entrada.DisponiblePorSede[s] = it.Disponible < 0 ? 0 : it.Disponible;
            }
            return true;
        }
    }

    /// <summary>Catálogo global = copia remota + inventario local (fuente de verdad de esta sede), ordenado por código.</summary>
    public EntradaCatalogo[] ObtenerCatalogo(ItemInventario[] locales)
    {
        EntradaCatalogo[] remotas;
        lock (_lock)
        {
            EntradaCatalogo[] orig = _remoto.RecorridoInOrden();
            remotas = new EntradaCatalogo[orig.Length];
            for (int i = 0; i < orig.Length; i++) remotas[i] = Clonar(orig[i]);
        }

        // Mezcla de dos arreglos ordenados por código (ambos vienen de recorridos in-orden).
        var res = new ArregloDinamico<EntradaCatalogo>(remotas.Length + locales.Length + 1);
        int r = 0, l = 0;
        while (r < remotas.Length || l < locales.Length)
        {
            int cmp = r >= remotas.Length ? 1
                    : l >= locales.Length ? -1
                    : string.Compare(remotas[r].Codigo, locales[l].Codigo, StringComparison.OrdinalIgnoreCase);

            if (cmp < 0) res.Agregar(remotas[r++]);
            else if (cmp > 0) res.Agregar(DesdeLocal(locales[l++]));
            else
            {
                EntradaCatalogo e = remotas[r++];
                ItemInventario it = locales[l++];
                e.Nombre = it.Nombre;
                e.Descripcion = it.Descripcion;
                e.Categoria = it.Categoria;
                e.PrecioUnitario = it.PrecioUnitario;
                e.DisponiblePorSede[_indiceLocal] = it.CantidadDisponible;
                res.Agregar(e);
            }
        }

        EntradaCatalogo[] arr = res.AArreglo();
        for (int i = 0; i < arr.Length; i++)
            for (int s = 0; s < arr[i].DisponiblePorSede.Length; s++)
                if (arr[i].DisponiblePorSede[s] < 0) arr[i].DisponiblePorSede[s] = 0;
        return arr;
    }

    /// <summary>Disponibilidad conocida por sede (la local se pasa aparte). Devuelve false si el producto no es conocido.</summary>
    public bool IntentarObtenerDisponibilidad(string codigo, int disponibleLocal, out int[] porSede)
    {
        porSede = new int[_sedes.Length];
        bool conocido = disponibleLocal >= 0;

        lock (_lock)
        {
            if (_remoto.IntentarBuscar(codigo, out EntradaCatalogo? e))
            {
                conocido = true;
                for (int i = 0; i < porSede.Length; i++)
                    porSede[i] = e.DisponiblePorSede[i] < 0 ? 0 : e.DisponiblePorSede[i];
            }
        }
        porSede[_indiceLocal] = disponibleLocal < 0 ? 0 : disponibleLocal;
        return conocido;
    }

    private EntradaCatalogo NuevaEntrada(string codigo)
    {
        var d = new int[_sedes.Length];
        for (int i = 0; i < d.Length; i++) d[i] = -1;
        return new EntradaCatalogo { Codigo = codigo.Trim(), DisponiblePorSede = d };
    }

    private EntradaCatalogo DesdeLocal(ItemInventario it)
    {
        EntradaCatalogo e = NuevaEntrada(it.Codigo);
        e.Nombre = it.Nombre;
        e.Descripcion = it.Descripcion;
        e.Categoria = it.Categoria;
        e.PrecioUnitario = it.PrecioUnitario;
        e.DisponiblePorSede[_indiceLocal] = it.CantidadDisponible;
        return e;
    }

    private static EntradaCatalogo Clonar(EntradaCatalogo o) => new()
    {
        Codigo = o.Codigo,
        Nombre = o.Nombre,
        Descripcion = o.Descripcion,
        Categoria = o.Categoria,
        PrecioUnitario = o.PrecioUnitario,
        DisponiblePorSede = (int[])o.DisponiblePorSede.Clone()
    };
}
