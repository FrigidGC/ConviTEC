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

// Puntos de entrega. "componente" indica a qué parte del grafo pertenecen:
// Guanacaste está aislado del resto.
const UBICACIONES_SIMULADAS = [
  { nombre: "Liberia", componente: "guanacaste", esSede: true },
  { nombre: "Cañas", componente: "guanacaste", esSede: false },
  { nombre: "Puntarenas", componente: "centro", esSede: false },
  { nombre: "Orotina", componente: "centro", esSede: false },
  { nombre: "Alajuela", componente: "centro", esSede: true },
  { nombre: "Heredia", componente: "centro", esSede: false },
  { nombre: "San José", componente: "centro", esSede: true },
  { nombre: "Cartago", componente: "centro", esSede: false },
  { nombre: "Paraíso", componente: "centro", esSede: false },
  { nombre: "Turrialba", componente: "centro", esSede: false },
  { nombre: "Guápiles", componente: "centro", esSede: false },
  { nombre: "Siquirres", componente: "centro", esSede: false },
  { nombre: "Limón", componente: "centro", esSede: true },
];

// Pedidos creados durante esta sesión (los usa el commit 4).
// Crea un pedido de prueba. items = [[codigo, cantidad], ...]
// "tiempo" es el tiempo de traslado en minutos (solo para entregados).
function pedidoSimulado(id, codigoSede, estado, fecha, destino, items, tiempo) {
  const detalle = [];
  let total = 0;
  for (let i = 0; i < items.length; i++) {
    const p = PRODUCTOS_SIMULADOS.find(x => x.codigo === items[i][0]);
    const cantidad = items[i][1];
    total += p.precio * cantidad;
    detalle.push({
      codigo: p.codigo,
      nombre: p.nombre,
      cantidad: cantidad,
      precio: p.precio,
      origenes: [{ sede: codigoSede, cantidad: cantidad }],
    });
  }
  return {
    id: id,
    fecha: fecha,
    estado: estado,
    sede: codigoSede,
    destino: destino,
    detalle: detalle,
    total: total,
    sedesParticipantes: [codigoSede],
    tiempo: tiempo,
  };
}

// Pedidos de ejemplo, en orden cronológico. Los nuevos se agregan al final.
const PEDIDOS_SIMULADOS = [
  pedidoSimulado("PED-S01", "SJO", "Entregado", "2026-11-20T11:00:00", "Cartago", [["P001", 10], ["P004", 5]], 45),
  pedidoSimulado("PED-S02", "SJO", "Entregado", "2026-11-21T15:00:00", "Heredia", [["P009", 6], ["P010", 4]], 20),
  pedidoSimulado("PED-S03", "SJO", "Entregado", "2026-11-23T11:00:00", "Turrialba", [["P002", 8], ["P012", 3]], 105),
  pedidoSimulado("PED-S04", "SJO", "Entregado", "2026-11-25T15:00:00", "Guápiles", [["P003", 5]], 70),
  pedidoSimulado("PED-S05", "SJO", "Cancelado", "2026-11-26T09:30:00", "Cañas", [["P001", 2]], null),
  pedidoSimulado("PED-S06", "SJO", "Pendiente", "2026-11-27T10:15:00", "Paraíso", [["P005", 6]], null),
  pedidoSimulado("PED-S07", "ALA", "Entregado", "2026-11-22T11:00:00", "Heredia", [["P004", 10], ["P008", 4]], 20),
  pedidoSimulado("PED-S08", "ALA", "Pendiente", "2026-11-27T09:00:00", "Orotina", [["P012", 5]], null),
  pedidoSimulado("PED-S09", "LIM", "Entregado", "2026-11-24T15:00:00", "Siquirres", [["P009", 8]], 65),
  pedidoSimulado("PED-S10", "LIB", "Entregado", "2026-11-24T11:00:00", "Cañas", [["P001", 12], ["P002", 6]], 65),
];
let contadorPedidos = 1;

function componenteDeSede(codigoSede) {
  return codigoSede === "LIB" ? "guanacaste" : "centro";
}

function rechazo(mensaje) {
  return { aceptado: false, mensaje: mensaje };
}

// ----- Grafo simulado (el real lo carga y calcula el backend) -----
// [origen, destino, minutos], tomadas de la tabla del PDF.
const RUTAS_SIMULADAS = [
  ["Liberia", "Cañas", 65],
  ["Puntarenas", "Orotina", 45],
  ["Puntarenas", "Alajuela", 80],
  ["Orotina", "Alajuela", 55],
  ["Alajuela", "San José", 35],
  ["Alajuela", "Heredia", 20],
  ["San José", "Heredia", 20],
  ["San José", "Cartago", 45],
  ["Cartago", "Paraíso", 15],
  ["Paraíso", "Turrialba", 45],
  ["San José", "Guápiles", 70],
  ["Guápiles", "Siquirres", 55],
  ["Siquirres", "Limón", 65],
  ["Turrialba", "Limón", 75],
  ["Guápiles", "Turrialba", 80],
];

function indiceUbicacion(nombre) {
  for (let i = 0; i < UBICACIONES_SIMULADAS.length; i++) {
    if (UBICACIONES_SIMULADAS[i].nombre === nombre) return i;
  }
  return -1;
}

// Matriz de adyacencia no dirigida. Infinity = no hay ruta directa.
function construirMatriz() {
  const n = UBICACIONES_SIMULADAS.length;
  const m = [];
  for (let i = 0; i < n; i++) {
    const fila = [];
    for (let j = 0; j < n; j++) fila.push(i === j ? 0 : Infinity);
    m.push(fila);
  }
  for (let k = 0; k < RUTAS_SIMULADAS.length; k++) {
    const a = indiceUbicacion(RUTAS_SIMULADAS[k][0]);
    const b = indiceUbicacion(RUTAS_SIMULADAS[k][1]);
    m[a][b] = RUTAS_SIMULADAS[k][2];
    m[b][a] = RUTAS_SIMULADAS[k][2];
  }
  return m;
}
const MATRIZ_SIMULADA = construirMatriz();

// Dijkstra simple sobre la matriz. Devuelve tiempos mínimos y predecesores.
function dijkstraSimulado(origen) {
  const n = UBICACIONES_SIMULADAS.length;
  const dist = [];
  const previo = [];
  const visitado = [];
  for (let i = 0; i < n; i++) {
    dist.push(Infinity);
    previo.push(-1);
    visitado.push(false);
  }
  dist[origen] = 0;

  for (let paso = 0; paso < n; paso++) {
    let u = -1;
    for (let i = 0; i < n; i++) {
      if (!visitado[i] && dist[i] !== Infinity && (u === -1 || dist[i] < dist[u])) u = i;
    }
    if (u === -1) break;
    visitado[u] = true;
    for (let v = 0; v < n; v++) {
      if (v === u || MATRIZ_SIMULADA[u][v] === Infinity) continue;
      if (dist[u] + MATRIZ_SIMULADA[u][v] < dist[v]) {
        dist[v] = dist[u] + MATRIZ_SIMULADA[u][v];
        previo[v] = u;
      }
    }
  }
  return { dist: dist, previo: previo };
}

// Nombres de las ubicaciones desde el origen hasta el destino, en orden.
function caminoHasta(previo, destino) {
  const camino = [];
  let actual = destino;
  while (actual !== -1) {
    camino.unshift(UBICACIONES_SIMULADAS[actual].nombre);
    actual = previo[actual];
  }
  return camino;
}

// Estado del recorrido de cada sede (en memoria).
const RECORRIDOS = {};
function recorridoDe(codigoSede) {
  if (!RECORRIDOS[codigoSede]) {
    // SEDES_SIMULADAS está definida en app.js y ya existe cuando se llama.
    RECORRIDOS[codigoSede] = {
      actual: SEDES_SIMULADAS[codigoSede].nombre,
      tiempoTotal: 0,
      pasos: [],
    };
  }
  return RECORRIDOS[codigoSede];
}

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

  // Lista de puntos de entrega.
  async destinos() {
    return UBICACIONES_SIMULADAS;
  },

  // Simula el registro de un pedido. items = [{ codigo, cantidad }]
  // Devuelve { aceptado, mensaje, pedido? }
  async crearPedido(codigoSede, destino, items) {
    if (!destino) return rechazo("Debe seleccionar un punto de entrega.");
    if (items.length === 0) {
      return rechazo("Debe indicar al menos un producto con cantidad mayor a cero.");
    }

    // 1. Validar cantidades y disponibilidad global.
    for (let i = 0; i < items.length; i++) {
      const it = items[i];
      const producto = PRODUCTOS_SIMULADOS.find(p => p.codigo === it.codigo);
      if (!producto) return rechazo("El producto " + it.codigo + " no existe en el catálogo.");
      if (!Number.isInteger(it.cantidad) || it.cantidad <= 0) {
        return rechazo("La cantidad de " + producto.nombre + " debe ser un entero mayor a cero.");
      }
      let disponible = 0;
      for (let j = 0; j < CODIGOS_SEDES.length; j++) {
        disponible += (EXISTENCIAS_SIMULADAS[CODIGOS_SEDES[j]] || {})[it.codigo] || 0;
      }
      if (disponible < it.cantidad) {
        return rechazo("No hay existencias suficientes de " + producto.nombre +
          ": se pidieron " + it.cantidad + " y hay " + disponible + " en todas las sedes.");
      }
    }

    // 2. Validar que exista ruta hacia el destino.
    const ubicacion = UBICACIONES_SIMULADAS.find(u => u.nombre === destino);
    if (!ubicacion) return rechazo("El destino " + destino + " no existe en la red.");
    if (ubicacion.componente !== componenteDeSede(codigoSede)) {
      return rechazo("No existe ruta desde esta sede hasta " + destino +
        " (están en componentes separados de la red). Se canceló el pedido completo " +
        "y se liberaron las reservas.");
    }

    // 3. Confirmar: primero la sede local, luego las demás.
    const orden = [codigoSede];
    for (let i = 0; i < CODIGOS_SEDES.length; i++) {
      if (CODIGOS_SEDES[i] !== codigoSede) orden.push(CODIGOS_SEDES[i]);
    }

    const detalle = [];
    const sedesParticipantes = [];
    let total = 0;

    for (let i = 0; i < items.length; i++) {
      const it = items[i];
      const producto = PRODUCTOS_SIMULADOS.find(p => p.codigo === it.codigo);
      let faltante = it.cantidad;
      const origenes = [];

      for (let j = 0; j < orden.length && faltante > 0; j++) {
        const c = orden[j];
        const existencias = EXISTENCIAS_SIMULADAS[c] || {};
        const tiene = existencias[it.codigo] || 0;
        const toma = Math.min(tiene, faltante);
        if (toma > 0) {
          existencias[it.codigo] = tiene - toma;
          faltante -= toma;
          origenes.push({ sede: c, cantidad: toma });
          if (!sedesParticipantes.includes(c)) sedesParticipantes.push(c);
        }
      }

      total += producto.precio * it.cantidad;
      detalle.push({
        codigo: producto.codigo,
        nombre: producto.nombre,
        cantidad: it.cantidad,
        precio: producto.precio,
        origenes: origenes,
      });
    }

    const pedido = {
      id: "PED-" + String(contadorPedidos++).padStart(4, "0"),
      fecha: new Date().toISOString(),
      estado: "Pendiente",
      sede: codigoSede,
      destino: destino,
      detalle: detalle,
      total: total,
      sedesParticipantes: sedesParticipantes,
    };
    PEDIDOS_SIMULADOS.push(pedido);

    return { aceptado: true, mensaje: "Pedido aceptado.", pedido: pedido };
  },

  // Pedidos de una sede, del más reciente al más antiguo.
  // soloEstado es opcional: "Pendiente", "Entregado", etc.
  async pedidosDeSede(codigoSede, soloEstado) {
    const resultado = [];
    for (let i = PEDIDOS_SIMULADOS.length - 1; i >= 0; i--) {
      const p = PEDIDOS_SIMULADOS[i];
      if (p.sede !== codigoSede) continue;
      if (soloEstado && p.estado !== soloEstado) continue;
      resultado.push(p);
    }
    return resultado;
  },

  async pedidosPendientes(codigoSede) {
    return this.pedidosDeSede(codigoSede, "Pendiente");
  },

  // Las ventas son los pedidos entregados.
  async ventas(codigoSede) {
    return this.pedidosDeSede(codigoSede, "Entregado");
  },

  // Ingresos por producto en una sede: [{ codigo, nombre, unidades, ingresos }]
  // Sin ordenar; la pantalla se encarga de ordenar con su propio algoritmo.
  async ingresosPorProducto(codigoSede) {
    const ventas = await this.ventas(codigoSede);
    const acumulado = [];
    for (let i = 0; i < ventas.length; i++) {
      const detalle = ventas[i].detalle;
      for (let j = 0; j < detalle.length; j++) {
        const d = detalle[j];
        let fila = acumulado.find(a => a.codigo === d.codigo);
        if (!fila) {
          fila = { codigo: d.codigo, nombre: d.nombre, unidades: 0, ingresos: 0 };
          acumulado.push(fila);
        }
        fila.unidades += d.cantidad;
        fila.ingresos += d.cantidad * d.precio;
      }
    }
    return acumulado;
  },

  // Estado de la pantalla de entregas: ubicación actual, pasos hechos
  // y pedidos pendientes con su tiempo desde la ubicación actual (null = inalcanzable).
  async estadoEntregas(codigoSede) {
    const r = recorridoDe(codigoSede);
    const pendientes = await this.pedidosPendientes(codigoSede);
    const { dist } = dijkstraSimulado(indiceUbicacion(r.actual));
    const filas = [];
    for (let i = 0; i < pendientes.length; i++) {
      const d = indiceUbicacion(pendientes[i].destino);
      const t = d === -1 ? Infinity : dist[d];
      filas.push({ pedido: pendientes[i], minutos: t === Infinity ? null : t });
    }
    return { actual: r.actual, tiempoTotal: r.tiempoTotal, pasos: r.pasos, pendientes: filas };
  },

  // Calcula la siguiente entrega: destino pendiente más cercano desde la ubicación actual.
  async siguienteEntrega(codigoSede) {
    const r = recorridoDe(codigoSede);
    const pendientes = await this.pedidosPendientes(codigoSede);
    if (pendientes.length === 0) {
      return { terminado: true, motivo: "No hay pedidos pendientes de entrega.", tiempoTotal: r.tiempoTotal, inalcanzables: [] };
    }

    const { dist, previo } = dijkstraSimulado(indiceUbicacion(r.actual));
    let mejor = -1;
    const inalcanzables = [];
    for (let i = 0; i < pendientes.length; i++) {
      const d = indiceUbicacion(pendientes[i].destino);
      if (d === -1 || dist[d] === Infinity) {
        if (!inalcanzables.includes(pendientes[i].destino)) inalcanzables.push(pendientes[i].destino);
        continue;
      }
      if (mejor === -1 || dist[d] < dist[mejor]) mejor = d;
    }

    if (mejor === -1) {
      return {
        terminado: true,
        motivo: "Los pedidos restantes no son alcanzables desde " + r.actual + ".",
        tiempoTotal: r.tiempoTotal,
        inalcanzables: inalcanzables,
      };
    }

    const nombreDestino = UBICACIONES_SIMULADAS[mejor].nombre;
    r.tiempoTotal += dist[mejor];

    // Todos los pedidos con ese destino se entregan en la misma visita.
    const entregados = [];
    for (let i = 0; i < pendientes.length; i++) {
      if (pendientes[i].destino === nombreDestino) {
        pendientes[i].estado = "Entregado";
        pendientes[i].tiempo = r.tiempoTotal;
        entregados.push(pendientes[i].id);
      }
    }

    const paso = {
      desde: r.actual,
      hasta: nombreDestino,
      camino: caminoHasta(previo, mejor),
      tiempo: dist[mejor],
      acumulado: r.tiempoTotal,
      pedidos: entregados,
    };
    r.pasos.push(paso);
    r.actual = nombreDestino;
    return { terminado: false, paso: paso, inalcanzables: inalcanzables };
  },

  // Vuelve el vehículo a la sede y pone el tiempo en 0 (no deshace entregas).
  async reiniciarRecorrido(codigoSede) {
    const r = recorridoDe(codigoSede);
    r.actual = SEDES_SIMULADAS[codigoSede].nombre;
    r.tiempoTotal = 0;
    r.pasos = [];
    return r;
  },

  // Suma unidades al inventario local. Si el producto no estaba registrado
  // en la sede, lo registra. Devuelve { aceptado, mensaje, ... }
  async agregarUnidades(codigoSede, codigoProducto, cantidad) {
    if (!codigoProducto) return rechazo("Debe seleccionar un producto.");
    const producto = PRODUCTOS_SIMULADOS.find(p => p.codigo === codigoProducto);
    if (!producto) return rechazo("El producto " + codigoProducto + " no existe en el catálogo.");
    if (!Number.isInteger(cantidad) || cantidad <= 0) {
      return rechazo("La cantidad debe ser un número entero mayor a cero.");
    }

    if (!EXISTENCIAS_SIMULADAS[codigoSede]) EXISTENCIAS_SIMULADAS[codigoSede] = {};
    const existencias = EXISTENCIAS_SIMULADAS[codigoSede];
    const eraNuevo = existencias[codigoProducto] === undefined;
    const anterior = eraNuevo ? 0 : existencias[codigoProducto];
    existencias[codigoProducto] = anterior + cantidad;

    return {
      aceptado: true,
      mensaje: "Unidades agregadas.",
      producto: producto,
      anterior: anterior,
      nueva: anterior + cantidad,
      eraNuevo: eraNuevo,
    };
  },
};