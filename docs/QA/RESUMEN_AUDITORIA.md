# Resumen de la auditoría — Zezame

**Fecha:** 2026-12-09 · **Versión:** commit `332df42` (rama `main`) · **Entorno:** local con BD PostgreSQL aislada, emails en modo log y Stripe desactivado.
Detalle: `AUDITORIA_FUNCIONAL_Y_PLAN_DE_PRUEBAS.md` · Plan: `ROADMAP_MEJORAS_COMERCIALES.md` · Evidencias: `evidencias/`.

---

### 1. ¿Qué se ha probado?
- 57 casos funcionales en API y navegador: autenticación, organizaciones y usuarios, roles, multi-tenancy, proyectos y tareas, temporizador, informes, exportación, facturación, landing, responsive, accesibilidad y seguridad.
- 154 comprobaciones automáticas de la API (`scripts/api_audit.py`).
- Un escenario de cálculo con resultado conocido.
- Los tests del repositorio: backend 78/78 y frontend 30/30.

### 2. ¿Cuál es el resultado global?
- **Casos funcionales:** 25 PASS y 32 FAIL.
- **Script de API:** 143 PASS y 11 FAIL.
- **Incidencias:** 1 crítica, 9 altas, 11 medias y 5 bajas.

### 3. ¿Es segura la aplicación?
**En la API, sí, en lo probado.** Las 26 pruebas de aislamiento y autorización entre organizaciones se superaron. También funcionan:
- La rotación del refresh token con detección de reutilización.
- La protección CSRF y el bloqueo por fuerza bruta.
- El escape de XSS.
- Las cabeceras de seguridad.
- La protección contra asignación masiva.

Hay dos puntos débiles:
- **En el navegador hay una fuga de datos entre usuarios** (INC-02). Si alguien cierra sesión y entra otra persona sin recargar la página, esta ve los datos de la anterior.
- **El access token sigue valiendo hasta 15 minutos después del logout** (riesgo bajo).

### 4. ¿Son fiables los datos de tiempo?
**No.**
- Cada tramo se trunca al minuto: 105 s reales se guardan como 1 min.
- «Horas totales» suma las pausas.
- Tras reanudar se pierden el proyecto y la tarea.
- Se aceptan entradas solapadas, futuras y de 456 h.
- Los días se calculan en UTC.
- No se puede corregir ni borrar ningún registro.

### 5. ¿Los cálculos de los informes son correctos?
Son coherentes entre la API, la UI y el CSV, pero **la cifra principal es incorrecta**. Con 11 h 15 min trabajadas y 45 min de pausa, el informe muestra:
- 12 h de «Horas totales».
- 11,2 h de «Tiempo focus», por el redondeo al par.
- Una entrada que empieza a las 00:30 hora de Madrid asignada al día anterior.

### 6. ¿Puede un administrador supervisar a su equipo?
**No, de forma útil.**
- Owner y Admin no ven los proyectos que no crearon.
- No hay informes por usuario ni por rango de fechas.
- No hay exportación a Excel ni a PDF.
- Solo existe un ranking mensual.

### 7. ¿Hay información falsa visible para el cliente?
**Sí.**
- Ajustes › Facturación muestra un «Plan Pro» de 9,99 €, una tarjeta «VISA 4242» y facturas inventadas.
- La landing tiene cifras y testimonios ficticios y anuncia una app móvil que no existe.
- El panel enseña una actividad reciente fija, una racha de 12 días y el nivel «Pro Timer».
- Semana, mes y productividad aparecen siempre a cero.

### 8. ¿Cómo es la experiencia de alta (onboarding)?
Mejorable:
- El modal de login sale recortado.
- Los requisitos de contraseña no se ven hasta que te equivocas.
- No hay icono de ojo en la invitación ni en el reset.
- Para recuperar la contraseña hay que escribir antes el email, y los errores no se muestran.
- Los nombres con tildes salen mal en la cabecera desde la primera pantalla.

### 9. ¿Se reproduce el feedback recibido?
**Se reproducen los 18 puntos.**
- **No implementados (9):** PDF, cumpleaños, informes por usuario y rango, periodos rápidos, Excel HH:mm, foto de perfil, corrección con auditoría, usuarios conectados y actividad reciente.
- **Con errores o parciales (9):** «Timer» en inglés, CSS de los controles, tareas desde el «+», ojo, requisitos de contraseña, tildes, objetivo fijo, Stop frente a Pausa y recuperación de contraseña.
- **Recuperación de contraseña:** en local la API funciona. El fallo en producción no se pudo verificar; las causas probables son un envío por Resend que falla sin avisar, un `FRONTEND_URL` mal configurado y una UI confusa.

### 10. ¿Qué no se pudo verificar?
- El envío real de emails.
- Los pagos con Stripe.
- La configuración de producción: `environment.prod.ts` apunta a localhost, y faltan por revisar `FRONTEND_URL` y que Swagger esté desactivado.
- La caducidad real de los tokens.
- SignalR con varias pestañas.
- Otros navegadores y dispositivos reales.
- Rendimiento y copias de seguridad.

### 11. ¿Qué hay que hacer antes de vender?
Los 12 elementos P0 del roadmap (BL-01 a BL-12):
- Eliminar los datos ficticios y añadir las páginas legales.
- Arreglar la fuga entre sesiones, las tildes y la recuperación de contraseña.
- Corregir el cálculo de pausas y la pérdida de segundos, y conservar el proyecto al reanudar.
- Dar a Owner y Admin visibilidad de todos los proyectos.
- Permitir la edición auditada de registros, con validación.
- Añadir informes por usuario y rango.

Estimación orientativa: 5–7 semanas para una persona.

### 12. ¿Qué está bien y conviene conservar?
- La arquitectura limpia y la buena cobertura de tests unitarios y de integración.
- El modelo de roles y su jerarquía.
- El límite de plazas por plan.
- El aislamiento multi-tenant.
- La gestión de sesión con cookie HttpOnly.
- La administración de plataforma con auditoría.
- El temporizador persistente.
- Una estética cuidada.

---

## Valoración final

# NO PREPARADA PARA COMERCIALIZACIÓN

Hay **1 incidencia crítica y 9 altas** abiertas: datos ficticios visibles para el cliente, una fuga de datos entre sesiones, registros de tiempo imprecisos que no se pueden corregir, informes que no sirven al responsable y la falta de marco legal. La base técnica y de seguridad es sólida. Con el bloque P0 resuelto y verificado, el producto estaría en condiciones de pasar a **BETA** con clientes reales y, tras el bloque P1, a comercialización.
