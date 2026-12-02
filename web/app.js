// ===== Configuración de la sede (desde el backend) =====
let SEDES_POR_CODIGO = {};
let CODIGOS_SEDES = [];
let sede = { codigo: "", nombre: "" };

function nombreSede(codigo) {
  return (SEDES_POR_CODIGO[codigo] && SEDES_POR_CODIGO[codigo].nombre) || codigo;
}

// ===== Utilidades =====
function esc(texto) {
  const mapa = { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" };
  return String(texto).replace(/[&<>"']/g, c => mapa[c]);
}

function colones(monto) {
  return "₡" + Number(monto).toLocaleString("es-CR");
}

// Categorías en orden de aparición (sin ordenar, para no usar sort en la web).
function categoriasDe(productos) {
  const categorias = [];
  for (let i = 0; i < productos.length; i++) {
    if (!categorias.includes(productos[i].categoria)) categorias.push(productos[i].categoria);
  }
  return categorias;
}

function etiquetaCantidad(cantidad) {
  if (cantidad === 0) return `<span class="etiqueta agotado">Agotado</span>`;
  if (cantidad <= 10) return `<span class="etiqueta bajo">${cantidad}</span>`;
  return String(cantidad);
}

function controlesFiltro(productos) {
  const opciones = categoriasDe(productos)
    .map(c => `<option value="${esc(c)}">${esc(c)}</option>`)
    .join("");
  return `
    <div class="filtros">
      <input id="buscar" type="search" placeholder="Buscar por código, nombre o descripción">
      <select id="filtro-categoria">
        <option value="">Todas las categorías</option>
        ${opciones}
      </select>
    </div>`;
}

function atributosFila(p) {
  const texto = (p.codigo + " " + p.nombre + " " + p.descripcion).toLowerCase();
  return `data-texto="${esc(texto)}" data-categoria="${esc(p.categoria)}"`;
}

function activarFiltro() {
  const buscar = document.getElementById("buscar");
  const categoria = document.getElementById("filtro-categoria");
  const aviso = document.getElementById("sin-resultados");
  const filas = document.querySelectorAll("tbody tr[data-texto]");
  if (!buscar || !categoria) return;

  function aplicar() {
    const q = buscar.value.trim().toLowerCase();
    const c = categoria.value;
    let visibles = 0;
    filas.forEach(fila => {
      const coincide =
        (q === "" || fila.dataset.texto.includes(q)) &&
        (c === "" || fila.dataset.categoria === c);
      fila.hidden = !coincide;
      if (coincide) visibles++;
    });
    aviso.hidden = visibles !== 0;
  }

  buscar.addEventListener("input", aplicar);
  categoria.addEventListener("change", aplicar);
}

// ===== Vistas =====
// Cada vista tiene render() (devuelve el HTML, puede ser async)
// y, opcionalmente, despues() que se ejecuta cuando el HTML ya está en pantalla.
function pendiente(titulo, commit) {
  return () => `
    <h2>${titulo}</h2>
    <div class="tarjeta">Pantalla pendiente (commit ${commit}).</div>`;
}

async function vistaInventario() {
  const productos = await Api.inventarioLocal(sede.codigo);
  if (productos.length === 0) {
    return `<h2>Inventario local</h2>
      <div class="tarjeta vacio">Esta sede no tiene productos registrados.</div>`;
  }

  const filas = productos.map(p => `
    <tr ${atributosFila(p)}>
      <td>${esc(p.codigo)}</td>
      <td>${esc(p.nombre)}</td>
      <td><span class="etiqueta">${esc(p.categoria)}</span></td>
      <td class="num">${colones(p.precio)}</td>
      <td class="num">${etiquetaCantidad(p.cantidad)}${p.reservada > 0 ? ` <small class="reservada">(${p.reservada} reserv.)</small>` : ""}</td>
    </tr>`).join("");

  return `
    <h2>Inventario local · ${esc(sede.nombre)}</h2>
    <div class="tarjeta">
      ${controlesFiltro(productos)}
      <div class="tabla-scroll">
        <table>
          <thead><tr>
            <th>Código</th><th>Nombre</th><th>Categoría</th>
            <th class="num">Precio</th><th class="num">Cantidad</th>
          </tr></thead>
          <tbody>${filas}</tbody>
        </table>
      </div>
      <div id="sin-resultados" class="vacio" hidden>No hay productos que coincidan.</div>
    </div>`;
}

async function vistaCatalogo() {
  const productos = await Api.catalogoGlobal();
  if (productos.length === 0) {
    return `<h2>Catálogo global</h2>
      <div class="tarjeta vacio">No hay productos en el catálogo.</div>`;
  }

  const encabezados = CODIGOS_SEDES.map(c =>
    `<th class="num ${c === sede.codigo ? "sede-actual" : ""}">${esc(nombreSede(c))}</th>`
  ).join("");

  const filas = productos.map(p => {
    let total = 0;
    const celdas = CODIGOS_SEDES.map(c => {
      const cantidad = p.existencias[c] || 0;
      total += cantidad;
      return `<td class="num ${c === sede.codigo ? "sede-actual" : ""}">${etiquetaCantidad(cantidad)}</td>`;
    }).join("");

    return `
      <tr ${atributosFila(p)}>
        <td>${esc(p.codigo)}</td>
        <td>${esc(p.nombre)}</td>
        <td><span class="etiqueta">${esc(p.categoria)}</span></td>
        <td class="num">${colones(p.precio)}</td>
        ${celdas}
        <td class="num"><b>${total}</b></td>
      </tr>`;
  }).join("");

  return `
    <h2>Catálogo global</h2>
    <div class="tarjeta">
      ${controlesFiltro(productos)}
      <div class="tabla-scroll">
        <table>
          <thead><tr>
            <th>Código</th><th>Nombre</th><th>Categoría</th><th class="num">Precio</th>
            ${encabezados}
            <th class="num">Total</th>
          </tr></thead>
          <tbody>${filas}</tbody>
        </table>
      </div>
      <div id="sin-resultados" class="vacio" hidden>No hay productos que coincidan.</div>
    </div>`;
}

// ----- Realizar pedido -----
let catalogoPedido = [];

async function vistaNuevoPedido() {
  catalogoPedido = await Api.catalogoGlobal();
  const destinos = await Api.destinos();

  if (catalogoPedido.length === 0) {
    return `<h2>Realizar pedido</h2>
      <div class="tarjeta vacio">No hay productos en el catálogo.</div>`;
  }

  const filas = catalogoPedido.map(p => {
    let total = 0;
    for (let i = 0; i < CODIGOS_SEDES.length; i++) total += p.existencias[CODIGOS_SEDES[i]] || 0;
    const local = p.existencias[sede.codigo] || 0;
    return `
      <tr ${atributosFila(p)}>
        <td>${esc(p.codigo)}</td>
        <td>${esc(p.nombre)}</td>
        <td class="num">${colones(p.precio)}</td>
        <td class="num">${etiquetaCantidad(local)}</td>
        <td class="num"><b>${total}</b></td>
        <td class="num">
          <input class="cantidad" type="number" min="0" max="${total}" step="1" value="0"
                 data-codigo="${esc(p.codigo)}" data-precio="${p.precio}" ${total === 0 ? "disabled" : ""}>
        </td>
      </tr>`;
  }).join("");

  const opciones = destinos.map(d => {
    const esActual = d.nombre === sede.ubicacionGrafo;
    let nota = "";
    if (esActual) nota = " (esta sede)";
    else if (!d.alcanzable) nota = " (sin ruta desde esta sede)";
    else if (d.esSede) nota = " (sede)";
    return `<option value="${esc(d.nombre)}" ${esActual ? "disabled" : ""}>${esc(d.nombre)}${nota}</option>`;
  }).join("");

  return `
    <h2>Realizar pedido · ${esc(sede.nombre)}</h2>
    <div class="tarjeta">
      ${controlesFiltro(catalogoPedido)}
      <div class="tabla-scroll">
        <table>
          <thead><tr>
            <th>Código</th><th>Nombre</th><th class="num">Precio</th>
            <th class="num">En esta sede</th><th class="num">En todas las sedes</th>
            <th class="num">Cantidad</th>
          </tr></thead>
          <tbody>${filas}</tbody>
        </table>
      </div>
      <div id="sin-resultados" class="vacio" hidden>No hay productos que coincidan.</div>

      <div class="bloque-pedido">
        <div>
          <label for="destino">Punto de entrega</label>
          <select id="destino">
            <option value="">Seleccione un destino</option>
            ${opciones}
          </select>
        </div>
        <button id="btn-pedido" class="boton" type="button">Registrar pedido</button>
        <div class="total-pedido">Total: <b id="total-pedido">${colones(0)}</b></div>
      </div>
      <div id="resultado-pedido"></div>
    </div>`;
}

function leerItemsPedido() {
  const items = [];
  document.querySelectorAll(".cantidad").forEach(input => {
    const texto = input.value.trim();
    if (texto === "" || Number(texto) === 0) return;
    items.push({ codigo: input.dataset.codigo, cantidad: Number(texto) });
  });
  return items;
}

function actualizarTotalPedido() {
  let total = 0;
  document.querySelectorAll(".cantidad").forEach(input => {
    const cantidad = Number(input.value);
    if (Number.isFinite(cantidad) && cantidad > 0) total += cantidad * Number(input.dataset.precio);
  });
  document.getElementById("total-pedido").textContent = colones(total);
}

function htmlResultado(res) {
  if (!res.aceptado) {
    return `<div class="resultado error"><b>Pedido rechazado.</b> ${esc(res.mensaje)}</div>`;
  }
  const p = res.pedido;
  const filas = p.detalle.map(d => `
    <tr>
      <td>${esc(d.nombre)}</td>
      <td class="num">${d.cantidad}</td>
      <td class="num">${colones(d.precio)}</td>
      <td>${d.origenes.map(o => esc(nombreSede(o.sede)) + " (" + o.cantidad + ")").join(", ")}</td>
    </tr>`).join("");
  return `
    <div class="resultado ok">
      <b>Pedido aceptado.</b> Código ${esc(p.id)} · Destino: ${esc(p.destino)} · Total: ${colones(p.total)}
      <div class="tabla-scroll"><table>
        <thead><tr><th>Producto</th><th class="num">Cantidad</th><th class="num">Precio</th><th>Sale de</th></tr></thead>
        <tbody>${filas}</tbody>
      </table></div>
    </div>`;
}

async function enviarPedido() {
  const boton = document.getElementById("btn-pedido");
  const destino = document.getElementById("destino").value;
  const items = leerItemsPedido();

  boton.disabled = true;
  try {
    const res = await Api.crearPedido(sede.codigo, destino, items);
    boton.disabled = false;
    if (res.aceptado) {
      // Se vuelve a dibujar el formulario para mostrar las existencias actualizadas.
      document.getElementById("contenido").innerHTML = await vistaNuevoPedido();
      activarPedido();
    }
    document.getElementById("resultado-pedido").innerHTML = htmlResultado(res);
  } catch (error) {
    document.getElementById("resultado-pedido").innerHTML =
      `<div class="resultado error">Error al registrar el pedido: ${esc(error.message)}</div>`;
    boton.disabled = false;
  }
}

function activarPedido() {
  activarFiltro();
  document.querySelectorAll(".cantidad").forEach(i => i.addEventListener("input", actualizarTotalPedido));
  document.getElementById("btn-pedido").addEventListener("click", enviarPedido);
}

// ----- Pedidos pendientes, historial de pedidos y de ventas -----
function fechaHora(iso) {
  return new Date(iso).toLocaleString("es-CR", { dateStyle: "short", timeStyle: "short" });
}

function htmlDetalle(pedido) {
  const items = pedido.detalle.map(d => {
    const origenes = d.origenes && d.origenes.length > 0
      ? ` · <small>${d.origenes.map(o => esc(o.sede) + ":" + o.cantidad).join(", ")}</small>`
      : "";
    return `<li>${esc(d.nombre)} × ${d.cantidad} <small>(${colones(d.precio)} c/u)</small>${origenes}</li>`;
  }).join("");
  return `<ul class="detalle">${items}</ul>`;
}

function htmlSedes(pedido) {
  return pedido.sedesParticipantes.map(c => esc(nombreSede(c))).join(", ");
}

function etiquetaEstado(estado) {
  return `<span class="etiqueta estado-${esc(estado.toLowerCase())}">${esc(estado)}</span>`;
}

async function vistaPendientes() {
  const pedidos = await Api.pedidosPendientes(sede.codigo);
  if (pedidos.length === 0) {
    return `<h2>Pedidos pendientes</h2>
      <div class="tarjeta vacio">No hay pedidos pendientes de entrega.</div>`;
  }
  const filas = pedidos.map(p => `
    <tr>
      <td>${esc(p.id)}</td>
      <td>${fechaHora(p.fecha)}</td>
      <td>${esc(p.destino)}</td>
      <td>${htmlDetalle(p)}</td>
      <td>${htmlSedes(p)}</td>
      <td class="num">${colones(p.total)}</td>
    </tr>`).join("");
  return `
    <h2>Pedidos pendientes · ${esc(sede.nombre)}</h2>
    <div class="tarjeta"><div class="tabla-scroll"><table>
      <thead><tr><th>Pedido</th><th>Fecha</th><th>Destino</th><th>Productos</th><th>Sedes</th><th class="num">Total</th></tr></thead>
      <tbody>${filas}</tbody>
    </table></div></div>`;
}

async function vistaHistorialPedidos() {
  const pedidos = await Api.pedidosDeSede(sede.codigo);
  if (pedidos.length === 0) {
    return `<h2>Historial de pedidos</h2>
      <div class="tarjeta vacio">Esta sede no ha registrado pedidos.</div>`;
  }
  const filas = pedidos.map(p => `
    <tr>
      <td>${esc(p.id)}</td>
      <td>${fechaHora(p.fecha)}</td>
      <td>
        ${etiquetaEstado(p.estado)}
        ${p.motivoRechazo ? `<div class="motivo-rechazo">${esc(p.motivoRechazo)}</div>` : ""}
      </td>
      <td>${esc(p.destino)}</td>
      <td>${htmlDetalle(p)}</td>
      <td>${htmlSedes(p) || "—"}</td>
      <td class="num">${colones(p.total)}</td>
    </tr>`).join("");
  return `
    <h2>Historial de pedidos · ${esc(sede.nombre)}</h2>
    <div class="tarjeta"><div class="tabla-scroll"><table>
      <thead><tr><th>Pedido</th><th>Fecha</th><th>Estado</th><th>Destino</th><th>Productos</th><th>Sedes</th><th class="num">Total</th></tr></thead>
      <tbody>${filas}</tbody>
    </table></div></div>`;
}

async function vistaHistorialVentas() {
  const ventas = await Api.ventas(sede.codigo);
  if (ventas.length === 0) {
    return `<h2>Historial de ventas</h2>
      <div class="tarjeta vacio">Esta sede aún no tiene ventas registradas.</div>`;
  }
  let ingresos = 0;
  const filas = ventas.map(v => {
    ingresos += v.total;
    return `
    <tr>
      <td>${esc(v.idVenta || "—")}</td>
      <td>${fechaHora(v.fecha)}</td>
      <td>${esc(v.id)}</td>
      <td>${esc(v.destino)}</td>
      <td>${htmlDetalle(v)}</td>
      <td class="num">${v.tiempo ? v.tiempo + " min" : "—"}</td>
      <td class="num">${colones(v.total)}</td>
    </tr>`;
  }).join("");
  return `
    <h2>Historial de ventas · ${esc(sede.nombre)}</h2>
    <div class="tarjeta"><div class="tabla-scroll"><table>
      <thead><tr><th>Venta</th><th>Fecha entrega</th><th>Pedido</th><th>Destino</th><th>Productos vendidos</th><th class="num">Traslado</th><th class="num">Monto total</th></tr></thead>
      <tbody>${filas}</tbody>
    </table></div>
    <div class="resumen">${ventas.length} ventas · Ingresos: <b>${colones(ingresos)}</b></div></div>`;
}

// ----- Producto estrella y peores pedidos (calculados en C# con ArbolAVL y MergeSort) -----
async function vistaEstrella() {
  const ranking = await Api.ingresosPorProducto(sede.codigo);
  if (ranking.length === 0) {
    return `<h2>Producto estrella</h2>
      <div class="tarjeta vacio">Esta sede aún no tiene ventas, no hay producto estrella.</div>`;
  }

  const maximo = ranking[0].ingresos;
  const ganadores = [];
  for (let i = 0; i < ranking.length; i++) {
    if (ranking[i].ingresos === maximo) ganadores.push(ranking[i]);
  }

  const tarjetas = ganadores.map(g => `
    <div class="tarjeta estrella">
      <h3>★ ${esc(g.nombre)}</h3>
      <p class="monto">${colones(g.ingresos)}</p>
      <p>${g.unidades} unidades vendidas × ${colones(Math.round(g.ingresos / g.unidades))} c/u</p>
    </div>`).join("");

  const filas = ranking.map((p, i) => `
    <tr>
      <td>${i + 1}</td>
      <td>${esc(p.codigo)}</td>
      <td>${esc(p.nombre)}</td>
      <td class="num">${p.unidades}</td>
      <td class="num">${colones(p.ingresos)}</td>
    </tr>`).join("");

  return `
    <h2>Producto estrella · ${esc(sede.nombre)}</h2>
    ${ganadores.length > 1 ? `<p>Hay un empate en ingresos entre ${ganadores.length} productos.</p>` : ""}
    ${tarjetas}
    <div class="tarjeta" style="margin-top:16px">
      <h3>Ranking de ingresos</h3>
      <div class="tabla-scroll"><table>
        <thead><tr><th>#</th><th>Código</th><th>Producto</th><th class="num">Unidades</th><th class="num">Ingresos</th></tr></thead>
        <tbody>${filas}</tbody>
      </table></div>
    </div>`;
}

async function vistaPeores() {
  const ordenados = await Api.peoresPedidos(sede.codigo);

  if (ordenados.length === 0) {
    return `<h2>Peores pedidos</h2>
      <div class="tarjeta vacio">No hay pedidos entregados con tiempo de traslado para evaluar.</div>`;
  }

  const CANTIDAD_PEORES = 3;

  const filas = ordenados.map((p, i) => {
    const esPeor = i < CANTIDAD_PEORES;
    const rend = p.rendimiento > 0 ? p.rendimiento : (p.tiempo > 0 ? p.total / p.tiempo : 0);
    return `
      <tr class="${esPeor ? "peor" : ""}">
        <td>${i + 1}</td>
        <td>${esc(p.id)} ${esPeor ? `<span class="etiqueta peor">Peor</span>` : ""}</td>
        <td>${fechaHora(p.fecha)}</td>
        <td>${esc(p.destino)}</td>
        <td class="num">${colones(p.total)}</td>
        <td class="num">${p.tiempo} min</td>
        <td class="num"><b>${colones(Math.round(rend))}/min</b></td>
      </tr>`;
  }).join("");

  return `
    <h2>Peores pedidos · ${esc(sede.nombre)}</h2>
    <div class="tarjeta">
      <div class="tabla-scroll"><table>
        <thead><tr><th>#</th><th>Pedido</th><th>Fecha</th><th>Destino</th>
          <th class="num">Monto</th><th class="num">Traslado</th><th class="num">Rendimiento</th></tr></thead>
        <tbody>${filas}</tbody>
      </table></div>
      <p class="nota">Rendimiento = monto de venta ÷ tiempo acumulado de traslado (ordenado con MergeSort en el backend; los ${CANTIDAD_PEORES} primeros se marcan como peores).</p>
    </div>`;
}

// ----- Entregas y recorrido -----
let avisoEntrega = ""; // mensaje del último cálculo, se muestra una sola vez

async function vistaEntregas() {
  const e = await Api.estadoEntregas(sede.codigo);
  const aviso = avisoEntrega;
  avisoEntrega = "";

  const filasPend = e.pendientes.map(f => `
    <tr>
      <td>${esc(f.pedido.id)}</td>
      <td>${esc(f.pedido.destino)}</td>
      <td>${htmlDetalle(f.pedido)}</td>
      <td class="num">${colones(f.pedido.total)}</td>
      <td class="num">${f.minutos === null
        ? `<span class="etiqueta agotado">Inalcanzable</span>`
        : f.minutos + " min"}</td>
    </tr>`).join("");

  const pendientes = e.pendientes.length === 0
    ? `<div class="vacio">No hay pedidos pendientes de entrega.</div>`
    : `<div class="tabla-scroll"><table>
        <thead><tr><th>Pedido</th><th>Destino</th><th>Productos</th>
          <th class="num">Total</th><th class="num">Desde ${esc(e.actual)}</th></tr></thead>
        <tbody>${filasPend}</tbody>
      </table></div>`;

  const filasPasos = e.pasos.map((p, i) => `
    <tr>
      <td>${i + 1}</td>
      <td class="camino">${p.camino.map(esc).join(" → ")}</td>
      <td>${p.pedidos.map(esc).join(", ")}</td>
      <td class="num">${p.tiempo} min</td>
      <td class="num"><b>${p.acumulado} min</b></td>
    </tr>`).join("");

  const recorrido = e.pasos.length === 0
    ? `<div class="vacio">Todavía no se ha entregado nada en este recorrido.</div>`
    : `<div class="tabla-scroll"><table>
        <thead><tr><th>#</th><th>Camino</th><th>Pedidos entregados</th>
          <th class="num">Tramo</th><th class="num">Acumulado</th></tr></thead>
        <tbody>${filasPasos}</tbody>
      </table></div>`;

  return `
    <h2>Entregas y recorrido · ${esc(sede.nombre)}</h2>
    <div class="tarjeta">
      <div class="estado-recorrido">
        <div>Ubicación actual<b>${esc(e.actual)}</b></div>
        <div>Tiempo total del recorrido<b>${e.tiempoTotal} min</b></div>
        <div>Pedidos pendientes<b>${e.pendientes.length}</b></div>
      </div>
      <div class="acciones">
        <button id="btn-siguiente" class="boton" type="button"
          ${e.pendientes.length === 0 ? "disabled" : ""}>Calcular siguiente entrega</button>
        <button id="btn-reiniciar" class="boton secundario" type="button">Nuevo recorrido (volver a la sede)</button>
      </div>
      ${aviso}
      <h3>Pedidos pendientes</h3>
      ${pendientes}
      <h3>Recorrido</h3>
      ${recorrido}
    </div>`;
}

async function refrescarEntregas() {
  document.getElementById("contenido").innerHTML = await vistaEntregas();
  activarEntregas();
}

async function calcularSiguiente() {
  document.getElementById("btn-siguiente").disabled = true;
  try {
    const res = await Api.siguienteEntrega(sede.codigo);
    if (res.terminado) {
      const lista = res.inalcanzables.length > 0
        ? ` Destinos inalcanzables: ${res.inalcanzables.map(esc).join(", ")}.` : "";
      avisoEntrega = `<div class="resultado ok"><b>Recorrido finalizado.</b> ${esc(res.motivo)}
        Tiempo total: ${res.tiempoTotal} min.${lista}</div>`;
    } else {
      const p = res.paso;
      const lista = res.inalcanzables.length > 0
        ? ` Quedan destinos inalcanzables: ${res.inalcanzables.map(esc).join(", ")}.` : "";
      avisoEntrega = `<div class="resultado ok"><b>Entrega realizada en ${esc(p.hasta)}</b>
        (${p.tiempo} min de tramo, ${p.acumulado} min acumulados). Pedidos: ${p.pedidos.map(esc).join(", ")}.${lista}</div>`;
    }
    await refrescarEntregas();
  } catch (error) {
    avisoEntrega = `<div class="resultado error">Error al calcular la entrega: ${esc(error.message)}</div>`;
    await refrescarEntregas();
  }
}

async function nuevoRecorrido() {
  await Api.reiniciarRecorrido(sede.codigo);
  avisoEntrega = "";
  await refrescarEntregas();
}

function activarEntregas() {
  document.getElementById("btn-siguiente").addEventListener("click", calcularSiguiente);
  document.getElementById("btn-reiniciar").addEventListener("click", nuevoRecorrido);
}

// ----- Agregar unidades al inventario local -----
let avisoStock = ""; // resultado del último registro, se muestra una sola vez

async function vistaAgregarStock() {
  const productos = await Api.catalogoGlobal();
  const aviso = avisoStock;
  avisoStock = "";

  const opciones = productos.map(p => {
    const local = p.existencias[sede.codigo] || 0;
    return `<option value="${esc(p.codigo)}">${esc(p.codigo)} · ${esc(p.nombre)} (en esta sede: ${local})</option>`;
  }).join("");

  const sinCatalogo = productos.length === 0;

  return `
    <h2>Agregar unidades · ${esc(sede.nombre)}</h2>
    <div class="tarjeta">
      <p>Registre las unidades que llegaron a esta sede o incorpore un producto nuevo al inventario local.</p>
      <div class="bloque-pedido">
        <div>
          <label for="stock-producto">Producto</label>
          <select id="stock-producto">
            ${sinCatalogo ? "" : `<option value="">Seleccione un producto</option>${opciones}`}
            <option value="__nuevo__" ${sinCatalogo ? "selected" : ""}>+ Registrar producto nuevo</option>
          </select>
        </div>
        <div>
          <label for="stock-cantidad">Unidades a agregar</label>
          <input id="stock-cantidad" class="cantidad" type="number" min="1" step="1" placeholder="0">
        </div>
        <button id="btn-stock" class="boton" type="button">Agregar al inventario</button>
      </div>
      <div id="campos-nuevo-producto" class="bloque-pedido" ${sinCatalogo ? "" : "hidden"}>
        <div>
          <label for="nuevo-codigo">Código</label>
          <input id="nuevo-codigo" class="campo-texto" type="text" placeholder="Ej. P013">
        </div>
        <div>
          <label for="nuevo-nombre">Nombre</label>
          <input id="nuevo-nombre" class="campo-texto" type="text" placeholder="Nombre del producto">
        </div>
        <div>
          <label for="nuevo-categoria">Categoría</label>
          <input id="nuevo-categoria" class="campo-texto" type="text" placeholder="Ej. Bebidas">
        </div>
        <div>
          <label for="nuevo-precio">Precio unitario (₡)</label>
          <input id="nuevo-precio" class="campo-texto" type="number" min="1" step="1" placeholder="0">
        </div>
        <div>
          <label for="nuevo-descripcion">Descripción</label>
          <input id="nuevo-descripcion" class="campo-texto" type="text" placeholder="Opcional">
        </div>
      </div>
      <div id="resultado-stock">${aviso}</div>
    </div>`;
}

async function enviarStock() {
  const boton = document.getElementById("btn-stock");
  const seleccion = document.getElementById("stock-producto").value;
  const texto = document.getElementById("stock-cantidad").value.trim();
  const cantidad = texto === "" ? NaN : Number(texto);

  let codigo = seleccion;
  let nuevoProducto = null;
  if (seleccion === "__nuevo__") {
    codigo = document.getElementById("nuevo-codigo").value.trim();
    nuevoProducto = {
      nombre: document.getElementById("nuevo-nombre").value.trim(),
      categoria: document.getElementById("nuevo-categoria").value.trim() || "General",
      descripcion: document.getElementById("nuevo-descripcion").value.trim(),
      precio: Number(document.getElementById("nuevo-precio").value),
    };
  }

  boton.disabled = true;
  try {
    const res = await Api.agregarUnidades(sede.codigo, codigo, cantidad, nuevoProducto);
    if (!res.aceptado) {
      document.getElementById("resultado-stock").innerHTML =
        `<div class="resultado error"><b>No se pudo agregar.</b> ${esc(res.mensaje)}</div>`;
      boton.disabled = false;
      return;
    }
    const nuevo = res.eraNuevo ? " El producto se registró por primera vez en esta sede." : "";
    avisoStock = `<div class="resultado ok"><b>${esc(res.mensaje)}</b> ${esc(res.producto.nombre)}:
      ${res.anterior} → <b>${res.nueva}</b> unidades.${nuevo}</div>`;
    // Se vuelve a dibujar para mostrar las existencias actualizadas.
    document.getElementById("contenido").innerHTML = await vistaAgregarStock();
    activarStock();
  } catch (error) {
    document.getElementById("resultado-stock").innerHTML =
      `<div class="resultado error">Error al agregar unidades: ${esc(error.message)}</div>`;
    boton.disabled = false;
  }
}

function activarStock() {
  const selector = document.getElementById("stock-producto");
  const bloqueNuevo = document.getElementById("campos-nuevo-producto");
  if (selector && bloqueNuevo) {
    selector.addEventListener("change", () => {
      bloqueNuevo.hidden = selector.value !== "__nuevo__";
    });
  }
  document.getElementById("btn-stock").addEventListener("click", enviarStock);
}

const VISTAS = [
  { grupo: "Consultas" },
  { id: "inventario", texto: "Inventario local", render: vistaInventario, despues: activarFiltro },
  { id: "catalogo", texto: "Catálogo global", render: vistaCatalogo, despues: activarFiltro },
  { id: "pendientes", texto: "Pedidos pendientes", render: vistaPendientes },
  { id: "historial-pedidos", texto: "Historial de pedidos", render: vistaHistorialPedidos },
  { id: "historial-ventas", texto: "Historial de ventas", render: vistaHistorialVentas },
  { id: "estrella", texto: "Producto estrella", render: vistaEstrella },
  { id: "peores", texto: "Peores pedidos", render: vistaPeores },
  { grupo: "Operaciones" },
  { id: "nuevo-pedido", texto: "Realizar pedido", render: vistaNuevoPedido, despues: activarPedido },
  { id: "entregas", texto: "Entregas y recorrido", render: vistaEntregas, despues: activarEntregas },
  { id: "agregar-stock", texto: "Agregar unidades", render: vistaAgregarStock, despues: activarStock },
];

// ===== Navegación =====
function construirMenu() {
  const menu = document.getElementById("menu");
  menu.innerHTML = VISTAS.map(v =>
    v.grupo
      ? `<div class="grupo">${v.grupo}</div>`
      : `<a href="#${v.id}" data-id="${v.id}">${v.texto}</a>`
  ).join("");
}

const PUERTOS_SEDES = { LIB: 5001, ALA: 5002, SJO: 5003, LIM: 5004 };

function renderizarEncabezado(info) {
  document.getElementById("sede-nombre").textContent = "Sede " + sede.nombre + " (" + sede.codigo + ")";
  const est = document.getElementById("sede-estado");
  if (info.rabbitConectado) {
    const sync = info.catalogoSincronizado ? " · Catálogo sincronizado" : "";
    est.innerHTML = `<span class="punto ok"></span>RabbitMQ conectado${sync}`;
  } else {
    est.innerHTML = `<span class="punto offline"></span>Sin conexión a RabbitMQ`;
  }

  const nav = document.getElementById("selector-sedes");
  if (nav && [5001, 5002, 5003, 5004].includes(Number(location.port))) {
    nav.innerHTML = CODIGOS_SEDES.map(c => {
      const p = PUERTOS_SEDES[c];
      const activo = c === sede.codigo ? "activa" : "";
      const url = `${location.protocol}//${location.hostname}:${p}/${location.hash}`;
      return `<a class="chip-sede ${activo}" data-puerto="${p}" href="${esc(url)}">${esc(c)}</a>`;
    }).join("");
  }
}

function actualizarEnlacesSedes() {
  document.querySelectorAll("#selector-sedes a[data-puerto]").forEach(a => {
    a.href = `${location.protocol}//${location.hostname}:${a.dataset.puerto}/${location.hash}`;
  });
}

let tokenVista = 0; // evita que una pantalla lenta pise a la que se abrió después

async function mostrarVista() {
  const id = location.hash.slice(1) || "inventario";
  const vista = VISTAS.find(v => v.id === id) || VISTAS.find(v => v.id === "inventario");
  const contenido = document.getElementById("contenido");
  const miToken = ++tokenVista;

  actualizarEnlacesSedes();
  document.querySelectorAll("#menu a").forEach(a =>
    a.classList.toggle("activo", a.dataset.id === vista.id)
  );
  contenido.innerHTML = `<p>Cargando...</p>`;

  try {
    const [html, info] = await Promise.all([vista.render(), Api.infoSede().catch(() => null)]);
    if (miToken !== tokenVista) return;
    if (info) renderizarEncabezado(info);
    contenido.innerHTML = html;
    if (vista.despues) vista.despues();
  } catch (error) {
    if (miToken !== tokenVista) return;
    contenido.innerHTML = `
      <h2>${esc(vista.texto)}</h2>
      <div class="tarjeta aviso-error">No se pudo cargar la pantalla: ${esc(error.message)}</div>`;
  }
}

// ===== Inicio =====
async function iniciar() {
  construirMenu();
  try {
    const info = await Api.infoSede();
    sede = info.actual;
    CODIGOS_SEDES = [];
    SEDES_POR_CODIGO = {};
    for (let i = 0; i < info.sedes.length; i++) {
      const s = info.sedes[i];
      CODIGOS_SEDES.push(s.codigo);
      SEDES_POR_CODIGO[s.codigo] = s;
    }
    renderizarEncabezado(info);
    window.addEventListener("hashchange", mostrarVista);
    await mostrarVista();
  } catch (error) {
    document.getElementById("sede-nombre").textContent = "Sin conexión";
    document.getElementById("sede-estado").textContent = "";
    document.getElementById("contenido").innerHTML =
      `<div class="tarjeta aviso-error">No se pudo conectar con el backend de la sede: ${esc(error.message)}</div>`;
  }
}

iniciar();