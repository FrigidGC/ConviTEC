// ===== Capa de acceso al backend real de la sede =====
// Mantiene el contrato de Api esperado por app.js usando fetch() relativo al mismo origen.

async function pedirJson(url, opciones = {}, estadosNegocio = []) {
  let resp;
  try {
    resp = await fetch(url, opciones);
  } catch (err) {
    throw new Error("No se pudo conectar con el servidor de la sede (" + err.message + ").");
  }

  const texto = await resp.text();
  let data = null;
  if (texto) {
    try {
      data = JSON.parse(texto);
    } catch {
      throw new Error("El servidor devolvió una respuesta JSON inválida (HTTP " + resp.status + ").");
    }
  }

  if (!resp.ok && !estadosNegocio.includes(resp.status)) {
    const msg = (data && (data.error || data.mensaje)) || ("Error HTTP " + resp.status);
    throw new Error(msg);
  }

  return { ok: resp.ok, status: resp.status, data };
}

function normalizarFecha(txt) {
  if (!txt) return "";
  return String(txt).replace(" ", "T");
}

function agruparDetalles(detalles) {
  const mapa = [];
  for (let i = 0; i < (detalles || []).length; i++) {
    const d = detalles[i];
    let item = null;
    for (let j = 0; j < mapa.length; j++) {
      if (mapa[j].codigo === d.codigoProducto) {
        item = mapa[j];
        break;
      }
    }
    if (!item) {
      item = {
        codigo: d.codigoProducto,
        nombre: d.nombreProducto || d.codigoProducto,
        cantidad: 0,
        precio: d.precioUnitario,
        origenes: [],
      };
      mapa.push(item);
    }
    item.cantidad += d.cantidad;
    if (d.sedeProveedora) {
      item.origenes.push({ sede: d.sedeProveedora, cantidad: d.cantidad });
    }
  }
  return mapa;
}

function normalizarPedido(p) {
  return {
    id: p.idPedido,
    fecha: normalizarFecha(p.fechaCreacion),
    estado: p.estado,
    sede: p.sedeOrigen,
    destino: p.destinoEntrega,
    detalle: agruparDetalles(p.detalles),
    total: p.montoTotal,
    sedesParticipantes: p.sedesParticipantes || [],
    tiempo: p.tiempoTrasladoMin > 0 ? p.tiempoTrasladoMin : null,
    motivoRechazo: p.motivoRechazo || "",
  };
}

function normalizarPaso(p) {
  return {
    desde: p.desde,
    hasta: p.hasta,
    camino: p.camino || [],
    tiempo: p.tiempoTramoMin,
    acumulado: p.tiempoAcumuladoMin,
    pedidos: p.pedidos || [],
  };
}

const Api = {
  // Información de la sede actual y lista de las 4 sedes.
  async infoSede() {
    const { data } = await pedirJson("/api/info");
    const sedes = data.sedes || [];
    const encontrada = sedes.find(s => s.codigo === data.sede);
    return {
      actual: {
        codigo: data.sede,
        nombre: encontrada ? encontrada.nombre : data.nombreSede,
        ubicacionGrafo: data.ubicacionGrafo,
      },
      sedes: sedes,
      rabbitConectado: Boolean(data.rabbitConectado),
    };
  },

  // Productos de esta sede con su cantidad local.
  async inventarioLocal() {
    const { data } = await pedirJson("/api/inventario/local");
    return (data.productos || []).map(p => ({
      codigo: p.codigo,
      nombre: p.nombre,
      descripcion: p.descripcion,
      categoria: p.categoria,
      precio: p.precioUnitario,
      cantidad: p.cantidadDisponible,
    }));
  },

  // Todos los productos con la cantidad disponible en cada sede.
  async catalogoGlobal() {
    const { data } = await pedirJson("/api/catalogo");
    return (data.productos || []).map(p => {
      const existencias = {};
      const disp = p.disponibilidad || [];
      for (let i = 0; i < disp.length; i++) {
        existencias[disp[i].sede] = disp[i].cantidad;
      }
      return {
        codigo: p.codigo,
        nombre: p.nombre,
        descripcion: p.descripcion,
        categoria: p.categoria,
        precio: p.precioUnitario,
        existencias: existencias,
      };
    });
  },

  // Lista de puntos de entrega de la red vial.
  async destinos() {
    const { data } = await pedirJson("/api/destinos");
    return (data.ubicaciones || []).map(u => ({
      nombre: u.nombre,
      componente: u.componente,
      esSede: Boolean(u.esSede),
      alcanzable: Boolean(u.alcanzable),
    }));
  },

  // Registra un pedido en el backend (reservas distribuidas + validación de ruta).
  async crearPedido(codigoSede, destino, items) {
    if (!destino) return { aceptado: false, mensaje: "Debe seleccionar un punto de entrega." };
    if (!items || items.length === 0) {
      return { aceptado: false, mensaje: "Debe indicar al menos un producto con cantidad mayor a cero." };
    }

    const { data } = await pedirJson(
      "/api/pedidos",
      {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ destinoEntrega: destino, items }),
      },
      [400, 422]
    );

    if (!data || !data.aceptado) {
      return {
        aceptado: false,
        mensaje: (data && (data.mensaje || data.error)) || "El pedido fue rechazado.",
      };
    }

    return {
      aceptado: true,
      mensaje: data.mensaje || "Pedido aceptado.",
      pedido: normalizarPedido(data.pedido),
    };
  },

  // Pedidos de la sede, del más reciente al más antiguo (opcionalmente filtrados por estado).
  async pedidosDeSede(codigoSede, soloEstado) {
    const { data } = await pedirJson("/api/pedidos");
    const lista = (data.pedidos || []).map(normalizarPedido);
    if (!soloEstado) return lista;
    return lista.filter(p => p.estado === soloEstado);
  },

  async pedidosPendientes() {
    const { data } = await pedirJson("/api/pedidos/pendientes");
    return (data.pedidos || []).map(normalizarPedido);
  },

  // Las ventas corresponden a los pedidos entregados.
  async ventas(codigoSede) {
    return this.pedidosDeSede(codigoSede, "Entregado");
  },

  // Ingresos por producto sin ordenar (vistaEstrella los ordena con su propio algoritmo).
  async ingresosPorProducto(codigoSede) {
    const ventas = await this.ventas(codigoSede);
    const acumulado = [];
    for (let i = 0; i < ventas.length; i++) {
      const detalle = ventas[i].detalle;
      for (let j = 0; j < detalle.length; j++) {
        const d = detalle[j];
        let fila = null;
        for (let k = 0; k < acumulado.length; k++) {
          if (acumulado[k].codigo === d.codigo) {
            fila = acumulado[k];
            break;
          }
        }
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

  // Estado actual del recorrido de entregas y tiempos Dijkstra desde la ubicación actual.
  async estadoEntregas() {
    const { data } = await pedirJson("/api/entregas/estado");
    return {
      actual: data.ubicacionActual,
      tiempoTotal: data.tiempoTotalMin,
      pasos: (data.pasos || []).map(normalizarPaso),
      pendientes: (data.pendientes || []).map(f => ({
        pedido: normalizarPedido(f.pedido),
        minutos: f.minutos < 0 ? null : f.minutos,
      })),
    };
  },

  // Calcula con Dijkstra y entrega todos los pedidos del destino más cercano.
  async siguienteEntrega() {
    const { data } = await pedirJson("/api/entregas/siguiente", { method: "POST" });
    if (data.terminado) {
      return {
        terminado: true,
        motivo: data.motivo,
        tiempoTotal: data.tiempoTotalMin,
        inalcanzables: data.inalcanzables || [],
      };
    }
    return {
      terminado: false,
      paso: normalizarPaso(data.paso),
      inalcanzables: data.inalcanzables || [],
    };
  },

  // Devuelve el vehículo a la sede y reinicia el tiempo y los pasos del recorrido.
  async reiniciarRecorrido() {
    const { data } = await pedirJson("/api/entregas/reiniciar", { method: "POST" });
    return data;
  },

  // Suma unidades al inventario local (o registra un producto nuevo) y sincroniza con las demás sedes vía RabbitMQ.
  async agregarUnidades(codigoSede, codigoProducto, cantidad, nuevoProducto = null) {
    const codigo = (codigoProducto || "").trim();
    if (!codigo) return { aceptado: false, mensaje: "Debe seleccionar o indicar un producto." };
    if (!Number.isInteger(cantidad) || cantidad <= 0) {
      return { aceptado: false, mensaje: "La cantidad debe ser un número entero mayor a cero." };
    }

    const cuerpo = { codigo, cantidad };
    if (nuevoProducto) {
      const nombre = (nuevoProducto.nombre || "").trim();
      const precio = Number(nuevoProducto.precioUnitario);
      if (!nombre) return { aceptado: false, mensaje: "Producto nuevo: el nombre es obligatorio." };
      if (!Number.isFinite(precio) || precio <= 0) {
        return { aceptado: false, mensaje: "Producto nuevo: el precio unitario debe ser mayor a cero." };
      }
      cuerpo.nombre = nombre;
      cuerpo.descripcion = (nuevoProducto.descripcion || "").trim();
      cuerpo.categoria = (nuevoProducto.categoria || "").trim();
      cuerpo.precioUnitario = precio;
    }

    const { ok, data } = await pedirJson(
      "/api/inventario/agregar",
      {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(cuerpo),
      },
      [400]
    );

    if (!ok || !data || !data.aceptado) {
      return {
        aceptado: false,
        mensaje: (data && (data.error || data.mensaje)) || "No se pudieron agregar las unidades.",
      };
    }

    return {
      aceptado: true,
      mensaje: data.mensaje || "Unidades agregadas.",
      producto: {
        codigo: data.producto.codigo,
        nombre: data.producto.nombre,
        precio: data.producto.precioUnitario,
        cantidad: data.producto.cantidadDisponible,
      },
      anterior: data.anterior,
      nueva: data.nueva,
      eraNuevo: Boolean(data.eraNuevo),
    };
  },
};
