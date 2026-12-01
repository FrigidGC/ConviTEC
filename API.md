# API REST de cada sede ConviTEC

Cada sede expone su API en su propio puerto (LIB 5001, ALA 5002, SJO 5003, LIM 5004). Todas las respuestas son JSON (UTF-8) con CORS abierto.
Errores: `{"error":"mensaje","codigo":"CODIGO"}`.

| Método y ruta | Descripción | Códigos |
|---|---|---|
| GET `/api/salud` (o `/api/info`) | Estado de la sede, conexión a RabbitMQ, contadores | 200 |
| GET `/api/destinos` | Destinos alcanzables desde la sede (BFS) | 200 |
| GET `/api/inventario/local` | Inventario de ESTA sede (disponible y reservado) | 200 |
| GET `/api/catalogo` | Catálogo global con disponibilidad por sede (viene de mensajes) | 200 |
| POST `/api/inventario/agregar` | `{"codigo","cantidad","nombre"?,"categoria"?,"descripcion"?,"precioUnitario"?}`; producto nuevo exige nombre y precio. Publica el cambio a las demás sedes | 201 / 400 |
| POST `/api/pedidos` | `{"destinoEntrega":"Heredia","items":[{"codigo":"P1","cantidad":3}]}`. Reserva en las sedes (protocolo por mensajes), valida ruta, confirma o libera | 201 aceptado / 422 rechazado (queda Cancelado con motivo) / 400 |
| GET `/api/pedidos[?estado=Pendiente\|Entregado\|Cancelado]` | Historial | 200 / 400 |
| GET `/api/pedidos/pendientes` | Pendientes de entrega | 200 |
| GET `/api/pedidos/{id}` | Detalle | 200 / 404 |
| GET `/api/entregas/siguiente` | Próximo destino por Dijkstra desde la ubicación actual, con recorrido y pedidos de ese destino | 200 |
| POST `/api/entregas/completar/{idPedido}` | Entrega el pedido (solo si va al destino más cercano); registra la venta | 200 / 404 / 409 (NO_PENDIENTE, NO_ES_SIGUIENTE) / 422 |
| POST `/api/entregas/reiniciar` | Vuelve el vehículo a la sede | 200 |
| GET `/api/ventas` | Ventas e ingresos totales | 200 |
| GET `/api/estadisticas/producto-estrella` | Producto con mayor ingreso | 200 |
| GET `/api/estadisticas/peores-pedidos[?limite=5]` | Ventas ordenadas por rendimiento (monto/tiempo) ascendente | 200 / 400 |

Ejemplo (PowerShell):

    Invoke-RestMethod -Method Post -Uri http://localhost:5001/api/pedidos -ContentType "application/json" `
      -Body '{"destinoEntrega":"Cañas","items":[{"codigo":"P1","cantidad":2}]}'
