using System;

namespace ConviTEC;

/// <summary>
/// Contratos de los payloads (campo "Contenido" del SobreMensaje).
/// Cada payload es un objeto JSON que se serializa dentro del string Contenido.
///
///  RESERVAR_STOCK      → PayloadReservar     {"idPedido":"..","items":[{"codigo":"P1","cantidad":3,"sede":"ALA"}]}
///  RESPUESTA_RESERVA   → PayloadRespuesta    {"fase":"RESERVA|CONFIRMACION|LIBERACION","aceptada":true,"motivo":"","idPedido":".."}
///  CONFIRMAR_RESERVA   → PayloadControl      {"idPedido":"..","motivo":""}
///  LIBERAR_RESERVA     → PayloadControl      {"idPedido":"..","motivo":".."}
///  SOLICITAR_SNAPSHOT  → "{}"
///  SYNC_INVENTARIO     → PayloadSync         {"modo":"SNAPSHOT|DELTA","secuencia":123,"items":[{...}]}
///
/// Toda la transacción (reservar/responder/confirmar/liberar) comparte el mismo IdCorrelacion del sobre.
/// </summary>
public static class FasesReserva
{
    public const string Reserva = "RESERVA";
    public const string Confirmacion = "CONFIRMACION";
    public const string Liberacion = "LIBERACION";
}

public static class ModosSync
{
    public const string Snapshot = "SNAPSHOT";
    public const string Delta = "DELTA";
}

/// <summary>Cantidad de un producto que una sede proveedora debe reservar.</summary>
public sealed class LineaReserva
{
    public string CodigoProducto { get; set; } = "";
    public int Cantidad { get; set; }
    public string SedeProveedora { get; set; } = "";

    public LineaReserva() { }

    public LineaReserva(string codigoProducto, int cantidad, string sedeProveedora)
    {
        CodigoProducto = codigoProducto;
        Cantidad = cantidad;
        SedeProveedora = sedeProveedora;
    }
}

public sealed class PayloadReservar
{
    public string IdPedido { get; set; } = "";
    public LineaReserva[] Items { get; set; } = Array.Empty<LineaReserva>();

    public string AJson()
    {
        var w = new JsonEscritor().AbrirObjeto().Campo("idPedido", IdPedido).Propiedad("items").AbrirArreglo();
        for (int i = 0; i < Items.Length; i++)
        {
            w.AbrirObjeto()
                .Campo("codigo", Items[i].CodigoProducto)
                .Campo("cantidad", Items[i].Cantidad)
                .Campo("sede", Items[i].SedeProveedora)
                .CerrarObjeto();
        }
        return w.CerrarArreglo().CerrarObjeto().ToString();
    }

    public static bool IntentarDesdeJson(string json, out PayloadReservar payload)
    {
        payload = new PayloadReservar();
        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Objeto) return false;

        JsonNodo[] nodos = raiz.Arreglo("items");
        var items = new LineaReserva[nodos.Length];
        for (int i = 0; i < nodos.Length; i++)
        {
            items[i] = new LineaReserva(
                nodos[i].Cadena("codigo").Trim(),
                nodos[i].Entero("cantidad"),
                nodos[i].Cadena("sede").Trim().ToUpperInvariant());
        }
        payload = new PayloadReservar { IdPedido = raiz.Cadena("idPedido"), Items = items };
        return true;
    }
}

public sealed class PayloadRespuesta
{
    public string Fase { get; set; } = FasesReserva.Reserva;
    public bool Aceptada { get; set; }
    public string Motivo { get; set; } = "";
    public string IdPedido { get; set; } = "";

    public string AJson() =>
        new JsonEscritor().AbrirObjeto()
            .Campo("fase", Fase)
            .Campo("aceptada", Aceptada)
            .Campo("motivo", Motivo)
            .Campo("idPedido", IdPedido)
            .CerrarObjeto().ToString();

    public static bool IntentarDesdeJson(string json, out PayloadRespuesta payload)
    {
        payload = new PayloadRespuesta();
        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Objeto) return false;
        payload = new PayloadRespuesta
        {
            Fase = raiz.Cadena("fase", FasesReserva.Reserva),
            Aceptada = raiz.Bool("aceptada"),
            Motivo = raiz.Cadena("motivo"),
            IdPedido = raiz.Cadena("idPedido")
        };
        return true;
    }
}

/// <summary>Payload de CONFIRMAR_RESERVA y LIBERAR_RESERVA.</summary>
public sealed class PayloadControl
{
    public string IdPedido { get; set; } = "";
    public string Motivo { get; set; } = "";

    public string AJson() =>
        new JsonEscritor().AbrirObjeto()
            .Campo("idPedido", IdPedido)
            .Campo("motivo", Motivo)
            .CerrarObjeto().ToString();

    public static bool IntentarDesdeJson(string json, out PayloadControl payload)
    {
        payload = new PayloadControl();
        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Objeto) return false;
        payload = new PayloadControl { IdPedido = raiz.Cadena("idPedido"), Motivo = raiz.Cadena("motivo") };
        return true;
    }
}

public sealed class ItemSync
{
    public string Codigo { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string Descripcion { get; set; } = "";
    public string Categoria { get; set; } = "";
    public decimal Precio { get; set; }
    public int Disponible { get; set; }
}

public sealed class PayloadSync
{
    public string Modo { get; set; } = ModosSync.Delta;
    public long Secuencia { get; set; }
    public ItemSync[] Items { get; set; } = Array.Empty<ItemSync>();

    public string AJson()
    {
        var w = new JsonEscritor().AbrirObjeto()
            .Campo("modo", Modo)
            .Campo("secuencia", Secuencia)
            .Propiedad("items").AbrirArreglo();
        for (int i = 0; i < Items.Length; i++)
        {
            ItemSync it = Items[i];
            w.AbrirObjeto()
                .Campo("codigo", it.Codigo)
                .Campo("nombre", it.Nombre)
                .Campo("descripcion", it.Descripcion)
                .Campo("categoria", it.Categoria)
                .Campo("precio", it.Precio)
                .Campo("disponible", it.Disponible)
                .CerrarObjeto();
        }
        return w.CerrarArreglo().CerrarObjeto().ToString();
    }

    public static bool IntentarDesdeJson(string json, out PayloadSync payload)
    {
        payload = new PayloadSync();
        if (!JsonNodo.IntentarParsear(json, out JsonNodo raiz) || raiz.Tipo != TipoJson.Objeto) return false;

        JsonNodo[] nodos = raiz.Arreglo("items");
        var items = new ItemSync[nodos.Length];
        for (int i = 0; i < nodos.Length; i++)
        {
            items[i] = new ItemSync
            {
                Codigo = nodos[i].Cadena("codigo").Trim(),
                Nombre = nodos[i].Cadena("nombre"),
                Descripcion = nodos[i].Cadena("descripcion"),
                Categoria = nodos[i].Cadena("categoria"),
                Precio = nodos[i].Decimal("precio"),
                Disponible = nodos[i].Entero("disponible")
            };
        }
        payload = new PayloadSync
        {
            Modo = raiz.Cadena("modo", ModosSync.Delta),
            Secuencia = raiz.Largo("secuencia"),
            Items = items
        };
        return true;
    }
}

public enum EstadoReserva
{
    Confirmada,
    RechazadaStock,
    RechazadaTimeout,
    RechazadaRuta,
    ErrorMensajeria,
    SolicitudInvalida
}

public sealed class ResultadoReserva
{
    public EstadoReserva Estado { get; set; }
    public bool Exito => Estado == EstadoReserva.Confirmada;
    public string IdTransaccion { get; set; } = "";
    public string IdPedido { get; set; } = "";
    public string Motivo { get; set; } = "";
    public string[] SedesParticipantes { get; set; } = Array.Empty<string>();
    public string[] Advertencias { get; set; } = Array.Empty<string>();
}
