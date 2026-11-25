using System;
using System.Globalization;
using System.Text;

namespace ConviTEC;

/// <summary>
/// Escritor JSON mínimo (sin colecciones nativas). Se encadena:
/// new JsonEscritor().AbrirObjeto().Campo("a", "x").CerrarObjeto().ToString()
/// </summary>
public sealed class JsonEscritor
{
    private readonly StringBuilder _sb = new(256);
    private bool _necesitaComa;

    public JsonEscritor AbrirObjeto() { Separador(); _sb.Append('{'); _necesitaComa = false; return this; }
    public JsonEscritor CerrarObjeto() { _sb.Append('}'); _necesitaComa = true; return this; }
    public JsonEscritor AbrirArreglo() { Separador(); _sb.Append('['); _necesitaComa = false; return this; }
    public JsonEscritor CerrarArreglo() { _sb.Append(']'); _necesitaComa = true; return this; }

    /// <summary>Escribe "clave": y deja el escritor listo para recibir el valor.</summary>
    public JsonEscritor Propiedad(string clave)
    {
        Separador();
        EscribirCadena(clave);
        _sb.Append(':');
        _necesitaComa = false;
        return this;
    }

    public JsonEscritor Cadena(string? valor) { Separador(); EscribirCadena(valor ?? ""); _necesitaComa = true; return this; }
    public JsonEscritor Entero(long valor) { Separador(); _sb.Append(valor.ToString(CultureInfo.InvariantCulture)); _necesitaComa = true; return this; }
    public JsonEscritor Decimal(decimal valor) { Separador(); _sb.Append(valor.ToString(CultureInfo.InvariantCulture)); _necesitaComa = true; return this; }
    public JsonEscritor Booleano(bool valor) { Separador(); _sb.Append(valor ? "true" : "false"); _necesitaComa = true; return this; }

    public JsonEscritor Campo(string clave, string? valor) => Propiedad(clave).Cadena(valor);
    public JsonEscritor Campo(string clave, long valor) => Propiedad(clave).Entero(valor);
    public JsonEscritor Campo(string clave, decimal valor) => Propiedad(clave).Decimal(valor);
    public JsonEscritor Campo(string clave, bool valor) => Propiedad(clave).Booleano(valor);

    public override string ToString() => _sb.ToString();

    private void Separador()
    {
        if (_necesitaComa) _sb.Append(',');
        _necesitaComa = false;
    }

    private void EscribirCadena(string texto)
    {
        _sb.Append('"');
        for (int i = 0; i < texto.Length; i++)
        {
            char c = texto[i];
            switch (c)
            {
                case '"': _sb.Append("\\\""); break;
                case '\\': _sb.Append("\\\\"); break;
                case '\b': _sb.Append("\\b"); break;
                case '\f': _sb.Append("\\f"); break;
                case '\n': _sb.Append("\\n"); break;
                case '\r': _sb.Append("\\r"); break;
                case '\t': _sb.Append("\\t"); break;
                default:
                    if (c < 0x20) _sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else _sb.Append(c);
                    break;
            }
        }
        _sb.Append('"');
    }
}

public enum TipoJson { Nulo, Booleano, Numero, Cadena, Arreglo, Objeto }

/// <summary>Nodo del árbol JSON leído. Los accesores nunca lanzan: devuelven el valor por defecto.</summary>
public sealed class JsonNodo
{
    private static readonly JsonNodo[] _sinElementos = Array.Empty<JsonNodo>();

    public TipoJson Tipo { get; private init; }
    public string Texto { get; private init; } = "";
    public bool Booleano { get; private init; }

    private string[] _claves = Array.Empty<string>();
    private JsonNodo[] _valores = _sinElementos;

    private JsonNodo() { }

    public JsonNodo[] Elementos => Tipo == TipoJson.Arreglo ? _valores : _sinElementos;

    public JsonNodo? Obtener(string clave)
    {
        if (Tipo != TipoJson.Objeto) return null;
        for (int i = 0; i < _claves.Length; i++)
            if (_claves[i] == clave) return _valores[i];
        return null;
    }

    public string Cadena(string clave, string defecto = "")
    {
        JsonNodo? n = Obtener(clave);
        return n != null && n.Tipo == TipoJson.Cadena ? n.Texto : defecto;
    }

    public int Entero(string clave, int defecto = 0)
    {
        JsonNodo? n = Obtener(clave);
        return n != null && n.Tipo == TipoJson.Numero &&
               int.TryParse(n.Texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : defecto;
    }

    public long Largo(string clave, long defecto = 0)
    {
        JsonNodo? n = Obtener(clave);
        return n != null && n.Tipo == TipoJson.Numero &&
               long.TryParse(n.Texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : defecto;
    }

    public decimal Decimal(string clave, decimal defecto = 0m)
    {
        JsonNodo? n = Obtener(clave);
        return n != null && n.Tipo == TipoJson.Numero &&
               decimal.TryParse(n.Texto, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal v) ? v : defecto;
    }

    public bool Bool(string clave, bool defecto = false)
    {
        JsonNodo? n = Obtener(clave);
        return n != null && n.Tipo == TipoJson.Booleano ? n.Booleano : defecto;
    }

    public JsonNodo[] Arreglo(string clave)
    {
        JsonNodo? n = Obtener(clave);
        return n != null ? n.Elementos : _sinElementos;
    }

    public static bool IntentarParsear(string? json, out JsonNodo nodo)
    {
        nodo = new JsonNodo { Tipo = TipoJson.Nulo };
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var lector = new Lector(json);
            JsonNodo raiz = lector.LeerValor(0);
            lector.SaltarEspacios();
            if (!lector.Terminado) return false;
            nodo = raiz;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private sealed class Lector
    {
        private const int ProfundidadMaxima = 32;
        private readonly string _s;
        private int _i;

        public Lector(string s) { _s = s; }

        public bool Terminado => _i >= _s.Length;

        public void SaltarEspacios()
        {
            while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
        }

        public JsonNodo LeerValor(int profundidad)
        {
            if (profundidad > ProfundidadMaxima) throw new FormatException("JSON demasiado anidado.");
            SaltarEspacios();
            if (_i >= _s.Length) throw new FormatException("JSON incompleto.");

            char c = _s[_i];
            if (c == '{') return LeerObjeto(profundidad);
            if (c == '[') return LeerArreglo(profundidad);
            if (c == '"') return new JsonNodo { Tipo = TipoJson.Cadena, Texto = LeerCadena() };
            if (c == '-' || char.IsDigit(c)) return LeerNumero();
            if (Coincide("true")) return new JsonNodo { Tipo = TipoJson.Booleano, Booleano = true };
            if (Coincide("false")) return new JsonNodo { Tipo = TipoJson.Booleano, Booleano = false };
            if (Coincide("null")) return new JsonNodo { Tipo = TipoJson.Nulo };
            throw new FormatException($"Carácter inesperado '{c}' en posición {_i}.");
        }

        private bool Coincide(string literal)
        {
            if (string.CompareOrdinal(_s, _i, literal, 0, literal.Length) != 0) return false;
            _i += literal.Length;
            return true;
        }

        private JsonNodo LeerObjeto(int profundidad)
        {
            _i++; // {
            var claves = new ArregloDinamico<string>(8);
            var valores = new ArregloDinamico<JsonNodo>(8);

            SaltarEspacios();
            if (_i < _s.Length && _s[_i] == '}') { _i++; return CrearObjeto(claves, valores); }

            while (true)
            {
                SaltarEspacios();
                if (_i >= _s.Length || _s[_i] != '"') throw new FormatException("Se esperaba una clave.");
                string clave = LeerCadena();
                SaltarEspacios();
                if (_i >= _s.Length || _s[_i] != ':') throw new FormatException("Se esperaba ':'.");
                _i++;
                claves.Agregar(clave);
                valores.Agregar(LeerValor(profundidad + 1));

                SaltarEspacios();
                if (_i >= _s.Length) throw new FormatException("Objeto sin cerrar.");
                if (_s[_i] == ',') { _i++; continue; }
                if (_s[_i] == '}') { _i++; break; }
                throw new FormatException("Se esperaba ',' o '}'.");
            }
            return CrearObjeto(claves, valores);
        }

        private static JsonNodo CrearObjeto(ArregloDinamico<string> claves, ArregloDinamico<JsonNodo> valores)
        {
            var nodo = new JsonNodo { Tipo = TipoJson.Objeto };
            nodo._claves = claves.AArreglo();
            nodo._valores = valores.AArreglo();
            return nodo;
        }

        private JsonNodo LeerArreglo(int profundidad)
        {
            _i++; // [
            var items = new ArregloDinamico<JsonNodo>(8);

            SaltarEspacios();
            if (_i < _s.Length && _s[_i] == ']') { _i++; return CrearArreglo(items); }

            while (true)
            {
                items.Agregar(LeerValor(profundidad + 1));
                SaltarEspacios();
                if (_i >= _s.Length) throw new FormatException("Arreglo sin cerrar.");
                if (_s[_i] == ',') { _i++; continue; }
                if (_s[_i] == ']') { _i++; break; }
                throw new FormatException("Se esperaba ',' o ']'.");
            }
            return CrearArreglo(items);
        }

        private static JsonNodo CrearArreglo(ArregloDinamico<JsonNodo> items)
        {
            var nodo = new JsonNodo { Tipo = TipoJson.Arreglo };
            nodo._valores = items.AArreglo();
            return nodo;
        }

        private JsonNodo LeerNumero()
        {
            int inicio = _i;
            while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] is '-' or '+' or '.' or 'e' or 'E')) _i++;
            return new JsonNodo { Tipo = TipoJson.Numero, Texto = _s.Substring(inicio, _i - inicio) };
        }

        private string LeerCadena()
        {
            _i++; // comilla de apertura
            var sb = new StringBuilder(32);
            while (_i < _s.Length)
            {
                char c = _s[_i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }

                if (_i >= _s.Length) break;
                char esc = _s[_i++];
                switch (esc)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (_i + 4 > _s.Length ||
                            !int.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            throw new FormatException("Secuencia \\u inválida.");
                        sb.Append((char)code);
                        _i += 4;
                        break;
                    default:
                        throw new FormatException($"Escape inválido '\\{esc}'.");
                }
            }
            throw new FormatException("Cadena sin cerrar.");
        }
    }
}
