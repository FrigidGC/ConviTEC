// ===== Datos simulados y capa de acceso =====
// En el commit 8 solo se reemplaza el contenido de "Api" por llamadas reales
// al backend. Las pantallas no cambian.

const PRODUCTOS_SIMULADOS = [
  { codigo: "P001", nombre: "Agua mineral 600 ml", descripcion: "Botella de agua mineral sin gas", categoria: "Bebidas", precio: 900 },
  { codigo: "P002", nombre: "Refresco de cola 500 ml", descripcion: "Bebida gaseosa sabor cola", categoria: "Bebidas", precio: 1100 },
  { codigo: "P003", nombre: "Jugo de naranja 1 L", descripcion: "Jugo natural en caja", categoria: "Bebidas", precio: 1800 },
  { codigo: "P004", nombre: "Papas fritas 150 g", descripcion: "Bolsa de papas sabor original", categoria: "Snacks", precio: 1500 },
  { codigo: "P005", nombre: "Galletas de chocolate", descripcion: "Paquete de 6 galletas", categoria: "Snacks", precio: 1200 },
  { codigo: "P006", nombre: "Maní salado 100 g", descripcion: "Bolsa de maní tostado con sal", categoria: "Snacks", precio: 1000 },
  { codigo: "P007", nombre: "Pan de molde", descripcion: "Pan blanco rebanado 500 g", categoria: "Panadería", precio: 2100 },
  { codigo: "P008", nombre: "Empanada de queso", descripcion: "Empanada horneada", categoria: "Panadería", precio: 1300 },
  { codigo: "P009", nombre: "Leche entera 1 L", descripcion: "Leche pasteurizada en caja", categoria: "Lácteos", precio: 1250 },
  { codigo: "P010", nombre: "Yogurt de fresa 200 g", descripcion: "Yogurt cremoso", categoria: "Lácteos", precio: 950 },
  { codigo: "P011", nombre: "Jabón de manos 250 ml", descripcion: "Jabón líquido antibacterial", categoria: "Aseo", precio: 2300 },
  { codigo: "P012", nombre: "Papel higiénico 4 rollos", descripcion: "Paquete doble hoja", categoria: "Aseo", precio: 2600 },
];

// Existencias por sede. Si un producto no aparece en una sede,
// esa sede no lo tiene registrado en su inventario local.
const EXISTENCIAS_SIMULADAS = {
  LIB: { P001: 40, P002: 25, P004: 12, P007: 8, P009: 30, P011: 0 },
  ALA: { P001: 60, P003: 18, P004: 30, P005: 22, P008: 15, P010: 9, P012: 20 },
  SJO: { P001: 80, P002: 50, P003: 35, P004: 45, P005: 40, P006: 28, P007: 20, P009: 60, P010: 25, P011: 14, P012: 30 },
  LIM: { P002: 15, P006: 5, P008: 10, P009: 22, P011: 7 },
};

const CODIGOS_SEDES = ["LIB", "ALA", "SJO", "LIM"];

const Api = {
  // Productos de una sede con su cantidad local.
  async inventarioLocal(codigoSede) {
    const existencias = EXISTENCIAS_SIMULADAS[codigoSede] || {};
    const resultado = [];
    for (let i = 0; i < PRODUCTOS_SIMULADOS.length; i++) {
      const p = PRODUCTOS_SIMULADOS[i];
      if (existencias[p.codigo] !== undefined) {
        resultado.push({ ...p, cantidad: existencias[p.codigo] });
      }
    }
    return resultado;
  },

  // Todos los productos con la cantidad disponible en cada sede (0 si no la tiene).
  async catalogoGlobal() {
    const resultado = [];
    for (let i = 0; i < PRODUCTOS_SIMULADOS.length; i++) {
      const p = PRODUCTOS_SIMULADOS[i];
      const porSede = {};
      for (let j = 0; j < CODIGOS_SEDES.length; j++) {
        const c = CODIGOS_SEDES[j];
        porSede[c] = (EXISTENCIAS_SIMULADAS[c] || {})[p.codigo] || 0;
      }
      resultado.push({ ...p, existencias: porSede });
    }
    return resultado;
  },
};