// ===== Configuración de la sede (temporal, datos simulados) =====
// En el commit 8 esto se reemplaza por una consulta al backend.
const SEDES_SIMULADAS = {
  LIB: { codigo: "LIB", nombre: "Liberia" },
  ALA: { codigo: "ALA", nombre: "Alajuela" },
  SJO: { codigo: "SJO", nombre: "San José" },
  LIM: { codigo: "LIM", nombre: "Limón" },
};

// Para probar otra sede: index.html?sede=LIB
function obtenerSede() {
  const codigo = new URLSearchParams(location.search).get("sede") || "SJO";
  return SEDES_SIMULADAS[codigo] || SEDES_SIMULADAS.SJO;
}

const sede = obtenerSede();

// ===== Vistas =====
// Cada vista es una función que devuelve el HTML de su pantalla.
// En los siguientes commits se reemplaza el marcador de cada una.
function pendiente(titulo, commit) {
  return () => `
    <h2>${titulo}</h2>
    <div class="tarjeta">Pantalla pendiente (commit ${commit}).</div>`;
}

const VISTAS = [
  { grupo: "Consultas" },
  { id: "inventario", texto: "Inventario local", render: pendiente("Inventario local", 2) },
  { id: "catalogo", texto: "Catálogo global", render: pendiente("Catálogo global", 2) },
  { id: "pendientes", texto: "Pedidos pendientes", render: pendiente("Pedidos pendientes", 4) },
  { id: "historial-pedidos", texto: "Historial de pedidos", render: pendiente("Historial de pedidos", 4) },
  { id: "historial-ventas", texto: "Historial de ventas", render: pendiente("Historial de ventas", 4) },
  { id: "estrella", texto: "Producto estrella", render: pendiente("Producto estrella", 5) },
  { id: "peores", texto: "Peores pedidos", render: pendiente("Peores pedidos", 5) },
  { grupo: "Operaciones" },
  { id: "nuevo-pedido", texto: "Realizar pedido", render: pendiente("Realizar pedido", 3) },
  { id: "entregas", texto: "Entregas y recorrido", render: pendiente("Entregas y recorrido", 6) },
  { id: "agregar-stock", texto: "Agregar unidades", render: pendiente("Agregar unidades", 7) },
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

function mostrarVista() {
  const id = location.hash.slice(1) || "inventario";
  const vista = VISTAS.find(v => v.id === id) || VISTAS.find(v => v.id === "inventario");

  document.getElementById("contenido").innerHTML = vista.render();
  document.querySelectorAll("#menu a").forEach(a =>
    a.classList.toggle("activo", a.dataset.id === vista.id)
  );
}

// ===== Inicio =====
document.getElementById("sede-nombre").textContent = "Sede " + sede.nombre;
document.getElementById("sede-codigo").textContent = "Código: " + sede.codigo;
construirMenu();
window.addEventListener("hashchange", mostrarVista);
mostrarVista();