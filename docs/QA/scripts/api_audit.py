#!/usr/bin/env python3
"""
Auditoría funcional y de seguridad de la API de Zezame (reproducible).

NO modifica código. Crea datos de prueba en la base a la que apunte la API, así que
EJECÚTALO SOLO CONTRA UN ENTORNO AISLADO (ver docs/QA/AUDITORIA_FUNCIONAL_Y_PLAN_DE_PRUEBAS.md §1).

Requisitos: Python 3.10+ (solo biblioteca estándar).

Variables de entorno:
  QA_API        URL base de la API            (por defecto https://localhost:7107/api)
  QA_PASSWORD   contraseña de prueba para todas las cuentas (obligatoria; 8+ car., mayúscula, minúscula y número)
  QA_API_LOG    ruta del log de la API (Email:Provider=Log) para leer enlaces de invitación/reset/verificación
  QA_PLATFORM_EMAIL  email del administrador de plataforma de prueba (por defecto platform.qa@zezame.test)
  QA_OUT        fichero JSON de resultados    (por defecto api_audit_results.json)
  QA_SKIP_SLOW  "1" para saltar las pruebas que esperan minutos reales del temporizador

Uso:
  python api_audit.py

Termina con código 1 si alguna comprobación falla (se usa en CI, BL-25). Las limitaciones
conocidas y ya planificadas se marcan KNOWN con su elemento del roadmap y no hacen fallar.
"""
import json
import os
import re
import ssl
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import base64

API = os.environ.get("QA_API", "https://localhost:7107/api").rstrip("/")
PW = os.environ.get("QA_PASSWORD") or sys.exit("Define QA_PASSWORD")
LOG = os.environ.get("QA_API_LOG", "")
PLATFORM_EMAIL = os.environ.get("QA_PLATFORM_EMAIL", "platform.qa@zezame.test")
OUT = os.environ.get("QA_OUT", "api_audit_results.json")
SKIP_SLOW = os.environ.get("QA_SKIP_SLOW") == "1"

CTX = ssl.create_default_context()
CTX.check_hostname = False
CTX.verify_mode = ssl.CERT_NONE  # solo localhost con certificado de desarrollo

RESULTS = []
CTXDATA = {}


class Resp:
    def __init__(self, status, body, headers):
        self.status = status
        self.raw = body
        self.headers = headers
        try:
            self.json = json.loads(body.decode("utf-8")) if body else None
        except Exception:
            self.json = None

    @property
    def msg(self):
        return (self.json or {}).get("message") if isinstance(self.json, dict) else None


class Client:
    """Un usuario: access token en memoria y refresh token (cookie zezame_rt) como haría el navegador."""

    def __init__(self, label):
        self.label = label
        self.token = None
        self.rt = None
        self.user = None

    def req(self, method, path, body=None, headers=None, auth=True, raw_body=None, cookie=True, retry=True):
        url = path if path.startswith("http") else API + path
        data = raw_body if raw_body is not None else (json.dumps(body).encode("utf-8") if body is not None else None)
        h = {"Content-Type": "application/json; charset=utf-8"}
        if auth and self.token:
            h["Authorization"] = "Bearer " + self.token
        if cookie and self.rt and "/auth/" in url:
            h["Cookie"] = "zezame_rt=" + self.rt
        h.update(headers or {})
        r = urllib.request.Request(url, data=data, method=method, headers=h)
        try:
            with urllib.request.urlopen(r, context=CTX, timeout=60) as resp:
                res = Resp(resp.status, resp.read(), resp.headers)
        except urllib.error.HTTPError as e:
            # Otro nombre que «body»: el reintento por límite de peticiones reenvía el cuerpo original.
            try:
                err_body = e.read()
            except Exception:  # p. ej. 413: el servidor corta la conexión antes de leer el cuerpo
                err_body = b""
            res = Resp(e.code, err_body, e.headers)
        # Límite por IP de /api/auth (10/min): esperar y reintentar. El bloqueo de cuenta NO se reintenta.
        if res.status == 429 and retry and res.msg and "Demasiadas peticiones" in res.msg:
            wait = int(res.headers.get("Retry-After") or 30) + 1
            print(f"   · límite de peticiones /auth alcanzado, espero {wait}s")
            time.sleep(wait)
            return self.req(method, path, body, headers, auth, raw_body, cookie, retry)
        for c in res.headers.get_all("Set-Cookie") or []:
            m = re.match(r"zezame_rt=([^;]*)", c)
            if m:
                self.rt = m.group(1) or None
        return res

    def take_session(self, res):
        if res.status == 200 and res.json and res.json.get("token"):
            self.token = res.json["token"]
            self.user = res.json.get("user")
        return res


def record(tid, name, actor, method, path, expected, res, ok=None, note="", known=None):
    """known: elemento del roadmap que ya recoge esta limitación (p. ej. "BL-36"). Si falla, queda
    como KNOWN y no hace fallar la ejecución; si pasa, conviene quitar la marca."""
    got = res.status if isinstance(res, Resp) else res
    if ok is None:
        ok = got in (expected if isinstance(expected, (list, tuple)) else [expected])
    msg = res.msg if isinstance(res, Resp) else None
    status = "PASS" if ok else ("KNOWN" if known else "FAIL")
    if known and not ok:
        note = f"{note} · pendiente en {known}".strip(" ·")
    RESULTS.append({"id": tid, "name": name, "actor": actor, "method": method, "path": path,
                    "expected": expected, "got": got, "status": status,
                    "message": msg, "note": note})
    print(f"[{status}] {tid} {name} -> {got} (esperado {expected}) {('· ' + note) if note else ''}{(' · ' + msg) if msg and not ok else ''}")
    return ok


def link_from_log(email, kind):
    """Último enlace (accept-invitation | reset-password | verify-email) enviado a 'email' según el log."""
    if not LOG:
        return None
    # Windows PowerShell 5.1 escribe `>` en UTF-16: se reconoce por la marca BOM.
    with open(LOG, "rb") as raw:
        head = raw.read(2)
    enc = "utf-16" if head in (b"\xff\xfe", b"\xfe\xff") else "utf-8-sig"
    with open(LOG, encoding=enc, errors="replace") as f:
        text = f.read()
    idx = text.rfind(f"Para: {email} ")
    if idx < 0:
        return None
    m = re.search(kind + r"\?token=([A-Za-z0-9_\-%\.~]+)", text[idx:])
    return urllib.parse.unquote(m.group(1)) if m else None


def jwt_payload(token):
    p = token.split(".")[1]
    p += "=" * (-len(p) % 4)
    return json.loads(base64.urlsafe_b64decode(p).decode("utf-8"))


def login(c, email, pw=PW):
    return c.take_session(c.req("POST", "/auth/login", {"email": email, "password": pw}, auth=False))


def invite_and_accept(inviter, email, role, full_name, tid):
    r = inviter.req("POST", "/invitations", {"email": email, "role": role})
    record(tid + "a", f"Invitar {email} como {role}", inviter.label, "POST", "/invitations", 200, r)
    tok = link_from_log(email, "accept-invitation")
    c = Client(email)
    if not tok:
        record(tid + "b", f"Aceptar invitación de {email}", "anónimo", "POST", "/auth/accept-invitation", 200, 0,
               ok=False, note="No se encontró el enlace en el log (QA_API_LOG)")
        return c
    pr = c.req("POST", "/auth/invitation-preview", {"token": tok}, auth=False)
    record(tid + "b", f"Vista previa de la invitación de {email}", "anónimo", "POST", "/auth/invitation-preview", 200, pr)
    r = c.take_session(c.req("POST", "/auth/accept-invitation", {"token": tok, "fullName": full_name, "password": PW}, auth=False))
    record(tid + "c", f"Aceptar invitación de {email}", "anónimo", "POST", "/auth/accept-invitation", 200, r)
    r2 = Client("x").req("POST", "/auth/accept-invitation", {"token": tok, "fullName": full_name, "password": PW}, auth=False)
    record(tid + "d", "Reutilizar el mismo enlace de invitación", "anónimo", "POST", "/auth/accept-invitation", [400, 404, 409], r2)
    return c


def main():
    # ------------------------------------------------------------------ REGISTRO
    print("\n== Registro y autenticación ==")
    oa, ob = Client("Owner A"), Client("Owner B")
    r = oa.take_session(oa.req("POST", "/auth/register", {
        "email": "owner.a@zezame.test", "password": PW, "fullName": "José Núñez Güell",
        "organizationName": "Fundación Ñandú QA"}, auth=False))
    record("API-AUTH-01", "Registro de organización A (con tildes)", "anónimo", "POST", "/auth/register", 200, r)
    record("API-AUTH-02", "El refresh token no viaja en el cuerpo y llega en cookie HttpOnly", "anónimo", "POST",
           "/auth/register", True, bool(r.json and r.json.get("refreshToken") is None and oa.rt),
           ok=bool(r.json and r.json.get("refreshToken") is None and oa.rt))
    if oa.token:
        name = jwt_payload(oa.token).get("name")
        record("API-ENC-01", "El JWT contiene el nombre con tildes en UTF-8", "Owner A", "-", "JWT",
               "José Núñez Güell", name, ok=(name == "José Núñez Güell"), note=f"name={name!r}")
    r = ob.take_session(ob.req("POST", "/auth/register", {
        "email": "owner.b@zezame.test", "password": PW, "fullName": "Bruno Beta",
        "organizationName": "Organización Beta QA"}, auth=False))
    record("API-AUTH-03", "Registro de organización B", "anónimo", "POST", "/auth/register", 200, r)

    # BL-37: un email que ya tiene cuenta puede crear otra organización, pero solo con la
    # contraseña que ya usa (si no, cualquiera podría enlazarse con una cuenta ajena).
    r = Client("x").req("POST", "/auth/register", {"email": "owner.a@zezame.test", "password": "OtraClave123",
                                                    "fullName": "Dup", "organizationName": "Dup"}, auth=False)
    record("API-AUTH-04", "Registro con email existente y otra contraseña", "anónimo", "POST", "/auth/register", 401, r,
           note=f"mensaje: {r.msg}")
    # Con un email propio de esta prueba, para no cambiar el login de Owner A.
    for org in ("Gestoría Núñez QA", "Cliente Peñalver QA"):
        r = Client("x").req("POST", "/auth/register", {"email": "consultor@zezame.test", "password": PW,
                                                        "fullName": "Íñigo Consultor", "organizationName": org}, auth=False)
        record("API-ORG-01" if org.startswith("Gestoría") else "API-ORG-02",
               f"Registro de «{org}» con el mismo email y contraseña (cuentas enlazadas, BL-37)",
               "anónimo", "POST", "/auth/register", 200, r)
    r = Client("x").req("POST", "/auth/login", {"email": "consultor@zezame.test", "password": PW}, auth=False)
    orgs = (r.json or {}).get("organizations") if isinstance(r.json, dict) else None
    record("API-ORG-03", "Login con cuenta en dos organizaciones pide elegir y no abre sesión", "anónimo", "POST",
           "/auth/login", 2, len(orgs or []), ok=bool(orgs) and len(orgs) == 2 and "token" not in (r.json or {}))
    r = Client("x").req("POST", "/auth/register", {"email": "weak@zezame.test", "password": "password1",
                                                    "fullName": "Weak", "organizationName": "Weak"}, auth=False)
    record("API-AUTH-05", "Registro con contraseña sin mayúscula", "anónimo", "POST", "/auth/register", 400, r,
           note=f"mensaje: {r.msg}")
    r = Client("x").req("POST", "/auth/register", {"email": "nospecial@zezame.test", "password": "Abcdefg1",
                                                    "fullName": "Sin Especiales", "organizationName": "Org Sin Especiales QA"}, auth=False)
    record("API-AUTH-06", "Contraseña sin carácter especial (Abcdefg1) es aceptada por la API", "anónimo", "POST",
           "/auth/register", 200, r, note="la API NO exige caracteres especiales")

    r = Client("x").req("POST", "/auth/login", {"email": "owner.a@zezame.test", "password": "Incorrecta1"}, auth=False)
    record("API-AUTH-07", "Login con contraseña incorrecta", "anónimo", "POST", "/auth/login", 401, r)
    r = Client("x").req("POST", "/auth/login", {"email": "noexiste@zezame.test", "password": "Incorrecta1"}, auth=False)
    record("API-AUTH-08", "Login con email inexistente: mismo mensaje genérico", "anónimo", "POST", "/auth/login", 401, r,
           note=f"mensaje: {r.msg}")

    # Refresh / CSRF / rotación
    r = oa.req("POST", "/auth/refresh", None, auth=False)
    record("API-AUTH-09", "Refresh con cookie pero sin cabecera X-Requested-With (CSRF)", "Owner A", "POST", "/auth/refresh", 403, r)
    old_rt = oa.rt
    r = oa.take_session(oa.req("POST", "/auth/refresh", None, auth=False, headers={"X-Requested-With": "XMLHttpRequest"}))
    record("API-AUTH-10", "Refresh con cookie y cabecera anti-CSRF (rotación)", "Owner A", "POST", "/auth/refresh", 200, r,
           note="cookie rotada" if oa.rt and oa.rt != old_rt else "la cookie NO cambió")
    thief = Client("ladrón")
    thief.rt = old_rt
    r = thief.req("POST", "/auth/refresh", None, auth=False, headers={"X-Requested-With": "XMLHttpRequest"})
    record("API-AUTH-11", "Reutilizar un refresh token ya rotado", "atacante", "POST", "/auth/refresh", 401, r)
    r = oa.req("POST", "/auth/refresh", None, auth=False, headers={"X-Requested-With": "XMLHttpRequest"})
    record("API-AUTH-12", "Tras la reutilización se revocan todas las sesiones del usuario", "Owner A", "POST",
           "/auth/refresh", 401, r)
    login(oa, "owner.a@zezame.test")

    # Token manipulado
    t = oa.token.split(".")
    bad = Client("x")
    bad.token = t[0] + "." + t[1] + "." + ("A" * len(t[2]))
    r = bad.req("GET", "/users/me")
    record("API-AUTH-13", "Access token con firma alterada", "atacante", "GET", "/users/me", 401, r)
    none_tok = base64.urlsafe_b64encode(b'{"alg":"none","typ":"JWT"}').decode().rstrip("=") + "." + t[1] + "."
    bad.token = none_tok
    r = bad.req("GET", "/users/me")
    record("API-AUTH-14", "Access token con alg=none", "atacante", "GET", "/users/me", 401, r)
    r = Client("anon").req("GET", "/users/me", auth=False)
    record("API-AUTH-15", "Endpoint protegido sin token", "anónimo", "GET", "/users/me", 401, r)

    # Verificación de email
    tok = link_from_log("owner.a@zezame.test", "verify-email")
    if tok:
        r = Client("x").req("POST", "/auth/verify-email", {"token": tok}, auth=False)
        record("API-AUTH-16", "Verificar email con el enlace recibido", "anónimo", "POST", "/auth/verify-email", 204, r)
        r = Client("x").req("POST", "/auth/verify-email", {"token": tok}, auth=False)
        record("API-AUTH-17", "Reutilizar el enlace de verificación", "anónimo", "POST", "/auth/verify-email", 400, r)

    # ------------------------------------------------------------------ ORGANIZACIÓN A: PERSONAS
    print("\n== Invitaciones, roles y plazas ==")
    me = oa.req("GET", "/users/me")
    record("API-ENC-02", "GET /users/me devuelve el nombre con tildes intacto", "Owner A", "GET", "/users/me",
           "José Núñez Güell", (me.json or {}).get("fullName"), ok=(me.json or {}).get("fullName") == "José Núñez Güell")

    aa = invite_and_accept(oa, "admin.a@zezame.test", "Admin", "Ana Administradora", "API-INV-01")
    ma = invite_and_accept(aa, "manager.a@zezame.test", "Manager", "Íñigo Ramírez", "API-INV-02")
    ea = invite_and_accept(aa, "employee.a@zezame.test", "Employee", "Lucía Peñalver", "API-INV-03")
    e2 = invite_and_accept(aa, "employee2.a@zezame.test", "Employee", "François Çelik Müller", "API-INV-04")
    eb = invite_and_accept(ob, "employee.b@zezame.test", "Employee", "Berta Beta", "API-INV-05")

    r = aa.req("POST", "/invitations", {"email": "otro.admin@zezame.test", "role": "Admin"})
    record("API-ROLE-01", "Admin invita a otro Admin (rol no inferior)", "Admin A", "POST", "/invitations", 403, r)
    r = ma.req("POST", "/invitations", {"email": "x1@zezame.test", "role": "Employee"})
    record("API-ROLE-02", "Manager intenta invitar", "Manager A", "POST", "/invitations", 403, r)
    r = ea.req("POST", "/invitations", {"email": "x2@zezame.test", "role": "Employee"})
    record("API-ROLE-03", "Employee intenta invitar", "Employee A", "POST", "/invitations", 403, r)
    r = oa.req("POST", "/invitations", {"email": "sexta@zezame.test", "role": "Employee"})
    record("API-SEAT-01", "Invitar a una 6.ª persona con el plan Gratis (5 plazas ocupadas)", "Owner A", "POST",
           "/invitations", [409, 400, 403], r, note=f"mensaje: {r.msg}")
    # BL-37: tener cuenta en otra organización ya no impide la invitación; aquí la frena el
    # límite de plazas (A está llena). Quien ya es miembro de A no se puede volver a invitar.
    r = oa.req("POST", "/invitations", {"email": "employee.b@zezame.test", "role": "Employee"})
    record("API-INV-06", "Invitar a alguien de otra organización con A llena (lo frena el límite de plazas)", "Owner A",
           "POST", "/invitations", 409, r, note=f"mensaje: {r.msg}")
    r = oa.req("POST", "/invitations", {"email": "employee.a@zezame.test", "role": "Employee"})
    record("API-INV-07", "Invitar a quien ya es miembro de la organización", "Owner A", "POST", "/invitations", 409, r,
           note=f"mensaje: {r.msg}")

    r = ea.req("GET", "/members")
    record("API-ROLE-04", "Employee lista miembros", "Employee A", "GET", "/members", 403, r)
    r = ma.req("GET", "/members")
    record("API-ROLE-05", "Manager lista miembros", "Manager A", "GET", "/members", 200, r)
    members = {m["email"]: m for m in (r.json or [])}
    CTXDATA["members"] = {k: v["id"] for k, v in members.items()}
    r = ma.req("PUT", f"/members/{members['employee.a@zezame.test']['id']}/role", {"role": "Manager"})
    record("API-ROLE-06", "Manager cambia el rol de un Employee", "Manager A", "PUT", "/members/{id}/role", 403, r)
    r = aa.req("PUT", f"/members/{members['employee2.a@zezame.test']['id']}/role", {"role": "Manager"})
    record("API-ROLE-07", "Admin asciende Employee2 a Manager", "Admin A", "PUT", "/members/{id}/role", 200, r)
    r = aa.req("PUT", f"/members/{members['employee2.a@zezame.test']['id']}/role", {"role": "Employee"})
    record("API-ROLE-08", "Admin devuelve Employee2 a Employee", "Admin A", "PUT", "/members/{id}/role", 200, r)
    r = aa.req("PUT", f"/members/{members['owner.a@zezame.test']['id']}/role", {"role": "Employee"})
    record("API-ROLE-09", "Admin intenta degradar al Owner", "Admin A", "PUT", "/members/{id}/role", 403, r)
    r = aa.req("PUT", f"/members/{members['admin.a@zezame.test']['id']}/role", {"role": "Employee"})
    record("API-ROLE-10", "Admin intenta cambiarse su propio rol", "Admin A", "PUT", "/members/{id}/role", [400, 403], r)
    r = aa.req("PUT", f"/members/{members['employee.a@zezame.test']['id']}/role", {"role": "Owner"})
    record("API-ROLE-11", "Admin intenta asignar el rol Owner", "Admin A", "PUT", "/members/{id}/role", [400, 403], r)

    r = aa.req("POST", f"/members/{members['employee2.a@zezame.test']['id']}/deactivate")
    record("API-MEM-01", "Admin desactiva a Employee2", "Admin A", "POST", "/members/{id}/deactivate", 200, r)
    r = e2.req("GET", "/users/me")
    record("API-MEM-02", "El access token de un usuario desactivado deja de servir al instante", "Employee2 A", "GET",
           "/users/me", 401, r)
    r = Client("x").req("POST", "/auth/login", {"email": "employee2.a@zezame.test", "password": PW}, auth=False)
    record("API-MEM-03", "Un usuario desactivado no puede iniciar sesión", "Employee2 A", "POST", "/auth/login", 401, r)
    r = aa.req("POST", f"/members/{members['employee2.a@zezame.test']['id']}/reactivate")
    record("API-MEM-04", "Admin reactiva a Employee2", "Admin A", "POST", "/members/{id}/reactivate", 200, r)
    login(e2, "employee2.a@zezame.test")
    # Baja definitiva (BL-23): sin tocar a nadie que se use después (el flujo completo está en AccountRemovalTests).
    r = aa.req("DELETE", "/members/00000000-0000-0000-0000-000000000001")
    record("API-MEM-05", "Dar de baja a un miembro que no existe", "Admin A", "DELETE", "/members/{id}", 404, r)
    r = aa.req("DELETE", f"/members/{oa.user['id'] if oa.user else ''}")
    record("API-MEM-06", "Admin intenta dar de baja al Owner", "Admin A", "DELETE", "/members/{id}", 403, r)

    # ------------------------------------------------------------------ PROYECTOS Y TAREAS
    print("\n== Proyectos y tareas ==")
    r = ea.req("POST", "/projects", {"name": "Proyecto de empleado", "description": "x"})
    record("API-PRJ-01", "Employee intenta crear un proyecto", "Employee A", "POST", "/projects", 403, r)
    r = ma.req("POST", "/projects", {"name": "Campaña de Navidad — Ñandú", "description": "Proyecto de prueba con tildes: áéíóú ñ ü ç",
                                     "color": "from-coral to-yellow", "emoji": "🎄"})
    record("API-PRJ-02", "Manager crea un proyecto", "Manager A", "POST", "/projects", 200, r)
    pa = (r.json or {}).get("id")
    CTXDATA["projectA"] = pa
    r = ob.req("POST", "/projects", {"name": "Proyecto B", "description": "B"})
    pb = (r.json or {}).get("id")
    record("API-PRJ-03", "Owner B crea un proyecto en B", "Owner B", "POST", "/projects", 200, r)
    r = ma.req("POST", f"/projects/{pa}/members/{members['employee.a@zezame.test']['id']}")
    record("API-PRJ-04", "Manager añade a Employee A al proyecto", "Manager A", "POST", "/projects/{id}/members/{uid}", 204, r)
    r = ma.req("PUT", f"/projects/{pa}", {"name": "Campaña de Navidad — Ñandú (editado)", "status": "Active"})
    record("API-PRJ-05", "Manager edita su proyecto", "Manager A", "PUT", "/projects/{id}", 200, r)
    r = ea.req("GET", f"/projects/{pa}")
    record("API-PRJ-06", "Employee miembro consulta el proyecto", "Employee A", "GET", "/projects/{id}", 200, r)
    r = e2.req("GET", f"/projects/{pa}")
    record("API-PRJ-07", "Employee NO miembro consulta el proyecto", "Employee2 A", "GET", "/projects/{id}", 404, r)
    r = ea.req("PUT", f"/projects/{pa}", {"name": "hack"})
    record("API-PRJ-08", "Employee miembro intenta editar el proyecto", "Employee A", "PUT", "/projects/{id}", 403, r)

    r = ma.req("POST", "/activities", {"name": "Diseñar cartelería", "description": "Tarea con tildes", "emoji": "🎨",
                                       "projectId": pa, "assignedToId": members['employee.a@zezame.test']['id'],
                                       "estimatedMinutes": 120})
    record("API-TSK-01", "Manager crea una tarea asignada a Employee A", "Manager A", "POST", "/activities", 200, r)
    ta = (r.json or {}).get("id")
    CTXDATA["taskA"] = ta
    # BL-19: un Employee del proyecto crea tareas para sí, pero no se las asigna a otra persona.
    r = ea.req("POST", "/activities", {"name": "x", "projectId": pa,
                                       "assignedToId": members['employee2.a@zezame.test']['id']})
    record("API-TSK-02", "Employee intenta crear una tarea asignada a otra persona", "Employee A", "POST", "/activities", 403, r)
    r = ea.req("GET", "/activities/my")
    record("API-TSK-03", "Employee consulta sus tareas asignadas", "Employee A", "GET", "/activities/my",
           200, r, note=f"{len(r.json or [])} tarea(s)")
    # BL-20: editar, cambiar de estado y borrar tareas (se borra una tarea de usar y tirar).
    r = ma.req("PUT", f"/activities/{ta}", {"name": "Diseñar cartelería", "description": "Tarea con tildes", "emoji": "🎨",
                                            "assignedToId": members['employee.a@zezame.test']['id'], "estimatedMinutes": 150})
    record("API-TSK-04", "Manager edita la tarea", "Manager A", "PUT", "/activities/{id}", 200, r)
    r = ma.req("PATCH", f"/activities/{ta}/status", {"status": "InProgress"})
    record("API-TSK-05", "Manager cambia el estado de la tarea", "Manager A", "PATCH", "/activities/{id}/status", 200, r)
    r = ma.req("POST", "/activities", {"name": "Tarea de usar y tirar", "projectId": pa})
    tmp_task = (r.json or {}).get("id")
    r = ma.req("DELETE", f"/activities/{tmp_task}")
    record("API-TSK-06", "Manager borra una tarea sin horas", "Manager A", "DELETE", "/activities/{id}", 204, r)
    r = ma.req("POST", "/activities", {"name": "x", "projectId": pa, "assignedToId": members.get('owner.b@zezame.test', {}).get('id') or ob.user['id']})
    record("API-MT-01", "Asignar una tarea de A a un usuario de B", "Manager A", "POST", "/activities", 404, r)

    # ------------------------------------------------------------------ MULTI-TENANT
    print("\n== Aislamiento entre organizaciones (B ataca recursos de A) ==")
    checks = [
        ("API-MT-02", "GET", f"/projects/{pa}", None, [404]),
        ("API-MT-03", "PUT", f"/projects/{pa}", {"name": "pwned"}, [403, 404]),
        ("API-MT-04", "DELETE", f"/projects/{pa}", None, [403, 404]),
        ("API-MT-05", "GET", f"/projects/{pa}/members", None, [404]),
        ("API-MT-06", "GET", f"/activities/by-project/{pa}", None, [404]),
        ("API-MT-07", "POST", "/activities", {"name": "x", "projectId": pa}, [403, 404]),
        ("API-MT-08", "POST", "/timeEntries/createManual", {"startTime": "2026-12-01T09:00:00Z", "endTime": "2026-12-01T10:00:00Z", "projectId": pa}, [403, 404]),
        ("API-MT-09", "POST", "/timeEntries/createManual", {"startTime": "2026-12-01T09:00:00Z", "endTime": "2026-12-01T10:00:00Z", "activityId": ta}, [403, 404]),
        ("API-MT-10", "POST", f"/projects/{pb}/members/{members['employee.a@zezame.test']['id']}", None, [403, 404]),
        ("API-MT-11", "PUT", f"/members/{members['employee.a@zezame.test']['id']}/role", {"role": "Manager"}, [403, 404]),
        ("API-MT-12", "POST", f"/members/{members['employee.a@zezame.test']['id']}/deactivate", None, [403, 404]),
        ("API-MT-13", "POST", f"/projects/{pa}/members/{eb.user['id'] if eb.user else '00000000-0000-0000-0000-000000000000'}", None, [403, 404]),
    ]
    for tid, verb, p, body, exp in checks:
        r = ob.req(verb, p, body)
        record(tid, f"Owner B: {verb} recurso de A", "Owner B (org B)", verb, p, exp, r)
    r = ma.req("POST", f"/projects/{pa}/members/{eb.user['id']}") if eb.user else None
    if r is not None:
        record("API-MT-14", "Manager A añade a un usuario de B a su proyecto", "Manager A", "POST",
               "/projects/{pa}/members/{uidB}", [403, 404], r)
    inv = oa.req("GET", "/invitations")
    inv_id = (inv.json or [{}])[0].get("id") if inv.json else None
    if inv_id:
        r = ob.req("POST", f"/invitations/{inv_id}/revoke")
        record("API-MT-15", "Owner B revoca una invitación de A", "Owner B", "POST", "/invitations/{id}/revoke", [403, 404], r)
        r = ob.req("POST", f"/invitations/{inv_id}/resend")
        record("API-MT-16", "Owner B reenvía una invitación de A", "Owner B", "POST", "/invitations/{id}/resend", [403, 404], r)
    notif = ea.req("GET", "/notifications")
    nid = (notif.json or [{}])[0].get("id") if notif.json else None
    if nid:
        r = ob.req("PATCH", f"/notifications/{nid}/read")
        record("API-MT-17", "Owner B marca como leída una notificación de Employee A", "Owner B", "PATCH", "/notifications/{id}/read", 404, r)
        r = ob.req("DELETE", f"/notifications/{nid}")
        record("API-MT-18", "Owner B borra una notificación de Employee A", "Owner B", "DELETE", "/notifications/{id}", 404, r)
    r = ob.req("GET", "/projects")
    names = [p["name"] for p in (r.json or [])]
    record("API-MT-19", "Owner B lista proyectos: solo ve los de B", "Owner B", "GET", "/projects", True,
           r, ok=(r.status == 200 and all("Ñandú" not in n for n in names)), note=f"proyectos: {names}")
    r = ob.req("GET", "/members")
    emails = [m["email"] for m in (r.json or [])]
    record("API-MT-20", "Owner B lista miembros: solo ve los de B", "Owner B", "GET", "/members", True, r,
           ok=(r.status == 200 and all(e.endswith("b@zezame.test") for e in emails)), note=f"{emails}")
    r = ob.req("GET", "/projects/GetMembersOrganization")
    emails = [m["email"] for m in (r.json or [])]
    record("API-MT-21", "Owner B: GetMembersOrganization solo devuelve B", "Owner B", "GET", "/projects/GetMembersOrganization",
           True, r, ok=(r.status == 200 and all(e.endswith("b@zezame.test") for e in emails)), note=f"{emails}")

    # ------------------------------------------------------------------ TIEMPO
    print("\n== Registros de tiempo ==")
    r = ea.req("POST", "/timeEntries/createManual", {"startTime": "2026-12-01T09:00:00Z", "endTime": "2026-12-01T10:30:00Z",
                                                    "description": "Entrada manual 90 min", "projectId": pa, "activityId": ta})
    record("API-TIME-01", "Entrada manual 09:00–10:30 UTC (90 min)", "Employee A", "POST", "/timeEntries/createManual", 200, r,
           note=f"durationMin={(r.json or {}).get('durationMin')}")
    manual_id = (r.json or {}).get("id")
    r = ea.req("POST", "/timeEntries/createManual", {"startTime": "2026-12-01T10:00:00Z", "endTime": "2026-12-01T11:00:00Z",
                                                    "description": "Solapada"})
    record("API-TIME-02", "Entrada manual solapada con otra (10:00–11:00)", "Employee A", "POST", "/timeEntries/createManual",
           409, r, note="la API la acepta: no hay control de solapes" if r.status == 200 else "")
    r = ea.req("POST", "/timeEntries/createManual", {"startTime": "2027-06-01T09:00:00Z", "endTime": "2027-06-01T10:00:00Z"})
    record("API-TIME-03", "Entrada manual en el futuro (junio 2027)", "Employee A", "POST", "/timeEntries/createManual", 400, r,
           note="la API acepta horas futuras" if r.status == 200 else "")
    r = ea.req("POST", "/timeEntries/createManual", {"startTime": "2026-10-01T00:00:00Z", "endTime": "2026-10-20T00:00:00Z"})
    record("API-TIME-04", "Entrada manual de 19 días seguidos (456 h)", "Employee A", "POST", "/timeEntries/createManual", 400, r,
           note="la API acepta una entrada de 27.360 min" if r.status == 200 else "")
    r = ea.req("POST", "/timeEntries/createManual", {"startTime": "2026-12-01T12:00:00Z", "endTime": "2026-12-01T11:00:00Z"})
    record("API-TIME-05", "Entrada manual con fin anterior al inicio", "Employee A", "POST", "/timeEntries/createManual", 400, r)
    # BL-11: corregir (con motivo) y borrar (con motivo) registros cerrados.
    r = ea.req("PUT", f"/timeEntries/{manual_id}", {"startTime": "2026-12-01T09:00:00Z", "endTime": "2026-12-01T10:30:00Z",
                                                   "description": "Entrada manual corregida", "projectId": pa, "activityId": ta,
                                                   "reason": "Faltaba la descripción"})
    record("API-TIME-06", "Corregir un registro con motivo", "Employee A", "PUT", "/timeEntries/{id}", 200, r)
    r = ea.req("PUT", f"/timeEntries/{manual_id}", {"startTime": "2026-12-01T09:00:00Z", "endTime": "2026-12-01T10:30:00Z",
                                                   "description": "x", "reason": ""})
    record("API-TIME-06b", "Corregir un registro sin motivo", "Employee A", "PUT", "/timeEntries/{id}", 400, r)
    r = ea.req("POST", "/timeEntries/createManual", {"startTime": "2026-12-02T09:00:00Z", "endTime": "2026-12-02T09:30:00Z",
                                                    "description": "Registro de usar y tirar"})
    tmp_entry = (r.json or {}).get("id")
    r = ea.req("DELETE", f"/timeEntries/{tmp_entry}", {"reason": "Duplicado"})
    record("API-TIME-06c", "Borrar un registro con motivo", "Employee A", "DELETE", "/timeEntries/{id}", 204, r)
    r = ea.req("GET", "/reports/day?date=2026-12-01")
    record("API-CALC-01", "Informe del día 2026-12-01: 90 min (el solape se rechazó)", "Employee A", "GET", "/reports/day", 90,
           (r.json or {}).get("totalMinutes"), note=f"totalMinutes={(r.json or {}).get('totalMinutes')}")

    r = ea.req("POST", "/timeEntries/pause")
    record("API-TIME-07", "Pausar sin temporizador en marcha", "Employee A", "POST", "/timeEntries/pause", 409, r)
    r = ea.req("POST", "/timeEntries/start", {"description": "Diseñar cartelería", "projectId": pa, "activityId": ta})
    record("API-TIME-08", "Iniciar temporizador con proyecto y tarea", "Employee A", "POST", "/timeEntries/start", 200, r)
    r2 = ea.req("POST", "/timeEntries/start", {"description": "doble"})
    record("API-TIME-09", "Iniciar un segundo temporizador a la vez", "Employee A", "POST", "/timeEntries/start", 400, r2)
    if not SKIP_SLOW:
        time.sleep(65)
        r = ea.req("POST", "/timeEntries/pause")
        record("API-TIME-10", "Pausar tras ~65 s de trabajo", "Employee A", "POST", "/timeEntries/pause", 200, r,
               note=f"devuelve la entrada de pausa (type={(r.json or {}).get('type')})")
        time.sleep(65)
        r = ea.req("POST", "/timeEntries/resume")
        record("API-TIME-11", "Reanudar tras ~65 s de pausa", "Employee A", "POST", "/timeEntries/resume", 200, r)
        time.sleep(40)
        r = ea.req("PATCH", "/timeEntries/stop", {"id": (r.json or {}).get("id")})
        record("API-TIME-12", "Detener tras ~40 s más de trabajo", "Employee A", "PATCH", "/timeEntries/stop", 200, r,
               note=f"durationMin del último tramo={(r.json or {}).get('durationMin')} (40 s reales)")
        today = time.strftime("%Y-%m-%d", time.gmtime())
        r = ea.req("GET", f"/reports/day?date={today}")
        CTXDATA["day_after_timer"] = r.json
        entries = (r.json or {}).get("entries", [])
        work = [e for e in entries if e["type"] == "Work"]
        resumed = [e for e in work if e.get("description") == "Trabajo reanudado"]
        record("API-CALC-02", "El tramo reanudado conserva proyecto y tarea", "Employee A", "GET", "/reports/day", True, r,
               ok=bool(resumed) and all(e.get("projectName") and e.get("activityName") for e in resumed),
               note=f"tramo reanudado: proyecto={resumed[0].get('projectName') if resumed else None}, tarea={resumed[0].get('activityName') if resumed else None}")
        real = 65 + 40
        record("API-CALC-03", "Minutos de trabajo registrados vs. reales (65 s + 40 s = 105 s)", "Employee A", "GET", "/reports/day",
               "1-2 min", r, ok=(r.json or {}).get("totalMinutes", 0) >= 1,
               note=f"totalMinutes={(r.json or {}).get('totalMinutes')} (los segundos de cada tramo se truncan)")

    # ------------------------------------------------------------------ INFORMES
    print("\n== Informes y permisos ==")
    r = ea.req("GET", "/reports/team?month=2026-12")
    record("API-REP-01", "Employee pide el ranking del equipo", "Employee A", "GET", "/reports/team", 403, r)
    r = ma.req("GET", "/reports/team?month=2026-12")
    record("API-REP-02", "Manager pide el ranking del equipo", "Manager A", "GET", "/reports/team", 200, r, note=json.dumps(r.json, ensure_ascii=False)[:200])
    r = oa.req("GET", "/reports/team?month=2026-12")
    record("API-REP-03", "Owner pide el ranking del equipo", "Owner A", "GET", "/reports/team", 200, r, note=json.dumps(r.json, ensure_ascii=False)[:200])
    r = ob.req("GET", "/reports/team?month=2026-12")
    record("API-MT-22", "Owner B: el ranking no incluye personas de A", "Owner B", "GET", "/reports/team", True, r,
           ok=(r.status == 200 and all("Lucía" not in m["name"] for m in (r.json or []))), note=json.dumps(r.json, ensure_ascii=False)[:200])
    # BL-12: informe por persona y rango de fechas.
    emp_a = members['employee.a@zezame.test']['id']
    r = oa.req("GET", f"/reports/range?from=2026-12-01&to=2026-12-31&userId={emp_a}")
    record("API-REP-04", "Informe de OTRA persona por rango de fechas (Owner)", "Owner A", "GET", "/reports/range", 200, r,
           ok=r.status == 200 and (r.json or {}).get("userId") == emp_a, note=f"workMinutes={(r.json or {}).get('workMinutes')}")
    r = ob.req("GET", f"/reports/range?from=2026-12-01&to=2026-12-31&userId={emp_a}")
    record("API-MT-23", "Owner B pide el informe de una persona de A", "Owner B", "GET", "/reports/range", [403, 404], r)
    r = ea.req("GET", "/reports/summary?month=2026-13")
    record("API-REP-05", "Mes inválido", "Employee A", "GET", "/reports/summary?month=2026-13", 400, r)
    # BL-14 / BL-16: exportación en servidor (Excel y PDF de registro de jornada).
    for fmt in ("xlsx", "pdf"):
        p = f"/reports/range/export?from=2026-12-01&to=2026-12-31&userId={emp_a}&format={fmt}"
        r = oa.req("GET", p)
        record("API-REP-06", f"Exportación en servidor ({fmt})", "Owner A", "GET", "/reports/range/export", 200, r,
               note=f"{len(r.raw or b'')} bytes")

    # ------------------------------------------------------------------ CONTRASEÑAS
    print("\n== Contraseñas ==")
    r = ea.req("POST", "/auth/change-password", {"currentPassword": "Incorrecta1", "newPassword": PW + "x"})
    record("API-PWD-01", "Cambio de contraseña con la actual incorrecta", "Employee A", "POST", "/auth/change-password", 401, r)
    r = ea.req("POST", "/auth/change-password", {"currentPassword": PW, "newPassword": "debil"})
    record("API-PWD-02", "Cambio a contraseña débil", "Employee A", "POST", "/auth/change-password", 400, r, note=f"mensaje: {r.msg}")
    other = Client("Employee A (2.ª sesión)")
    login(other, "employee.a@zezame.test")
    r = ea.req("POST", "/auth/change-password", {"currentPassword": PW, "newPassword": PW + "N"})
    record("API-PWD-03", "Cambio de contraseña correcto", "Employee A", "POST", "/auth/change-password", 204, r)
    r = other.req("POST", "/auth/refresh", None, auth=False, headers={"X-Requested-With": "XMLHttpRequest"})
    record("API-PWD-04", "El cambio de contraseña cierra las demás sesiones (refresh)", "Employee A (otra sesión)", "POST", "/auth/refresh", 401, r)
    r = ea.req("POST", "/auth/change-password", {"currentPassword": PW + "N", "newPassword": PW})
    record("API-PWD-05", "Restaurar la contraseña de prueba", "Employee A", "POST", "/auth/change-password", 204, r)

    # Bloqueo por fuerza bruta + recuperación de contraseña (cuenta employee.b)
    print("\n== Bloqueo y recuperación de contraseña ==")
    last = None
    for i in range(5):
        last = Client("x").req("POST", "/auth/login", {"email": "employee.b@zezame.test", "password": f"Mala{i}Clave"}, auth=False)
    r = Client("x").req("POST", "/auth/login", {"email": "employee.b@zezame.test", "password": PW}, auth=False, retry=True)
    record("API-LOCK-01", "Tras 5 fallos la cuenta se bloquea (incluso con la contraseña buena)", "Employee B", "POST", "/auth/login",
           429, r, note=f"mensaje: {r.msg}")
    r = Client("x").req("POST", "/auth/forgot-password", {"email": "noexiste@zezame.test"}, auth=False)
    record("API-RST-01", "Olvidé mi contraseña con email inexistente: respuesta neutra", "anónimo", "POST", "/auth/forgot-password", 204, r)
    r = Client("x").req("POST", "/auth/forgot-password", {"email": "employee.b@zezame.test"}, auth=False)
    record("API-RST-02", "Olvidé mi contraseña con email existente", "anónimo", "POST", "/auth/forgot-password", 204, r)
    tok1 = link_from_log("employee.b@zezame.test", "reset-password")
    record("API-RST-03", "Se genera el email con el enlace /reset-password?token=…", "sistema", "-", "log", True, 0,
           ok=bool(tok1), note="enlace encontrado en el log" if tok1 else "sin enlace en el log")
    time.sleep(1)
    Client("x").req("POST", "/auth/forgot-password", {"email": "employee.b@zezame.test"}, auth=False)
    tok2 = link_from_log("employee.b@zezame.test", "reset-password")
    if tok1 and tok2 and tok1 != tok2:
        r = Client("x").req("POST", "/auth/reset-password", {"token": tok1, "newPassword": PW}, auth=False)
        record("API-RST-04", "Un enlace anterior queda invalidado al pedir otro", "anónimo", "POST", "/auth/reset-password", 400, r)
    r = Client("x").req("POST", "/auth/reset-password", {"token": "token-inventado", "newPassword": PW}, auth=False)
    record("API-RST-05", "Reset con token inventado", "anónimo", "POST", "/auth/reset-password", 400, r)
    if tok2:
        r = Client("x").req("POST", "/auth/reset-password", {"token": tok2, "newPassword": "debil"}, auth=False)
        record("API-RST-06", "Reset con contraseña que no cumple la política", "anónimo", "POST", "/auth/reset-password", 400, r, note=f"mensaje: {r.msg}")
        r = Client("x").req("POST", "/auth/reset-password", {"token": tok2, "newPassword": PW}, auth=False)
        record("API-RST-07", "Reset con el enlace válido", "anónimo", "POST", "/auth/reset-password", 204, r)
        r = Client("x").req("POST", "/auth/reset-password", {"token": tok2, "newPassword": PW}, auth=False)
        record("API-RST-08", "Reutilizar el enlace de reset", "anónimo", "POST", "/auth/reset-password", 400, r)
        r = login(Client("x"), "employee.b@zezame.test")
        record("API-RST-09", "Login tras el reset (y desbloqueo de la cuenta)", "Employee B", "POST", "/auth/login", 200, r)

    # ------------------------------------------------------------------ PLATAFORMA
    print("\n== Administración de plataforma ==")
    r = oa.req("GET", "/platform/stats")
    record("API-PLAT-01", "Owner de organización pide métricas de plataforma", "Owner A", "GET", "/platform/stats", 403, r)
    pa_admin = Client("Platform")
    r = login(pa_admin, PLATFORM_EMAIL)
    record("API-PLAT-02", "Login del administrador de plataforma", "Platform Admin", "POST", "/auth/login", 200, r)
    r = pa_admin.req("GET", "/platform/stats")
    record("API-PLAT-03", "Métricas de plataforma", "Platform Admin", "GET", "/platform/stats", 200, r, note=json.dumps(r.json)[:160])
    r = pa_admin.req("GET", "/platform/organizations?search=Beta")
    orgb = ((r.json or {}).get("items") or [{}])[0].get("id")
    record("API-PLAT-04", "Buscar organizaciones", "Platform Admin", "GET", "/platform/organizations", 200, r)
    r = pa_admin.req("GET", "/projects")
    record("API-PLAT-05", "El admin de plataforma no ve proyectos de clientes", "Platform Admin", "GET", "/projects", True, r,
           ok=(r.status in (200, 403) and not (r.json or [])), note=f"status={r.status}, {len(r.json or [])} proyectos")
    if orgb:
        r = pa_admin.req("POST", f"/platform/organizations/{orgb}/suspend", {"reason": ""})
        record("API-PLAT-06", "Suspender sin motivo", "Platform Admin", "POST", "/platform/organizations/{id}/suspend", 400, r)
        r = pa_admin.req("POST", f"/platform/organizations/{orgb}/suspend", {"reason": "Prueba de auditoría QA"})
        record("API-PLAT-07", "Suspender organización B", "Platform Admin", "POST", "/platform/organizations/{id}/suspend", 200, r)
        r = ob.req("GET", "/projects")
        record("API-PLAT-08", "Usuario de B pierde el acceso al instante", "Owner B", "GET", "/projects", 401, r)
        r = pa_admin.req("POST", f"/platform/organizations/{orgb}/reactivate", {"reason": "Fin de la prueba QA"})
        record("API-PLAT-09", "Reactivar organización B", "Platform Admin", "POST", "/platform/organizations/{id}/reactivate", 200, r)
        r = pa_admin.req("GET", f"/platform/audit?organizationId={orgb}")
        record("API-PLAT-10", "La auditoría registra suspensión y reactivación", "Platform Admin", "GET", "/platform/audit", True, r,
               ok=(r.status == 200 and (r.json or {}).get("total", len((r.json or {}).get("items", []))) >= 2),
               note=json.dumps(r.json, ensure_ascii=False)[:200])

    security_tail(oa, ea, ma, ob)


def security_tail(oa, ea, ma, ob):
    # ------------------------------------------------------------------ SEGURIDAD VARIA
    print("\n== Seguridad general ==")
    req = urllib.request.Request(API + "/projects", method="OPTIONS", headers={
        "Origin": "https://evil.example", "Access-Control-Request-Method": "GET"})
    try:
        with urllib.request.urlopen(req, context=CTX) as resp:
            acao = resp.headers.get("Access-Control-Allow-Origin")
    except urllib.error.HTTPError as e:
        acao = e.headers.get("Access-Control-Allow-Origin")
    record("API-SEC-01", "CORS: origen no permitido no recibe Access-Control-Allow-Origin", "atacante", "OPTIONS", "/projects",
           None, 0, ok=(acao is None), note=f"ACAO={acao}")
    r = oa.req("GET", "/users/me")
    hdrs = {k: r.headers.get(k) for k in ("X-Content-Type-Options", "X-Frame-Options", "Referrer-Policy",
                                          "Content-Security-Policy", "Cache-Control", "Server")}
    record("API-SEC-02", "Cabeceras de seguridad en /api", "Owner A", "GET", "/users/me", True, r,
           ok=bool(hdrs["X-Content-Type-Options"] and hdrs["X-Frame-Options"] and not hdrs["Server"]), note=json.dumps(hdrs))
    r = oa.req("POST", "/projects", raw_body=b'{"name":"' + b"a" * 1_100_000 + b'"}')
    record("API-SEC-03", "Cuerpo de más de 1 MB", "Owner A", "POST", "/projects", 413, r)
    r = ea.req("PUT", "/users/me", {"fullName": "Lucía Peñalver", "role": "Owner", "isPlatformAdmin": True, "organizationId": ob.user["id"] if ob.user else None})
    me2 = ea.req("GET", "/users/me")
    record("API-SEC-04", "Asignación masiva: PUT /users/me con role/isPlatformAdmin se ignora", "Employee A", "PUT", "/users/me",
           "Employee", me2.json.get("role") if me2.json else None, ok=(me2.json or {}).get("role") == "Employee")
    r = ea.req("PUT", "/users/me", {"email": "owner.b@zezame.test"})
    record("API-SEC-05", "Cambiar mi email a uno ya usado por otra cuenta", "Employee A", "PUT", "/users/me", 409, r)
    r = ma.req("POST", "/projects", {"name": "<img src=x onerror=alert('xss')>", "description": "<script>alert(1)</script>"})
    record("API-SEC-06", "Proyecto con HTML/JS en el nombre (se guarda; Angular debe escaparlo)", "Manager A", "POST", "/projects", 200, r)
    r = ea.req("GET", "/projects/no-es-un-guid")
    record("API-SEC-07", "Identificador mal formado", "Employee A", "GET", "/projects/no-es-un-guid", [400, 404], r)
    r = Client("anon").req("GET", API.replace("/api", "") + "/swagger/index.html", auth=False)
    record("API-SEC-08", "Swagger accesible (solo debería en Development)", "anónimo", "GET", "/swagger", 200, r,
           note="entorno Development")
    r = ea.req("GET", "/timeEntries?from=2026-12-01T00:00:00Z&to=2026-12-01T23:59:59Z")
    record("API-SEC-09", "Listado de entradas: solo devuelve las propias", "Employee A", "GET", "/timeEntries", 200, r,
           note=f"{len(r.json or [])} entradas")

    # Logout
    r = oa.req("POST", "/auth/logout", None, auth=False, headers={"X-Requested-With": "XMLHttpRequest"})
    record("API-AUTH-18", "Logout revoca el refresh token", "Owner A", "POST", "/auth/logout", 204, r)
    oa.rt = oa.rt or None
    r = oa.req("POST", "/auth/refresh", None, auth=False, headers={"X-Requested-With": "XMLHttpRequest"})
    record("API-AUTH-19", "Refresh tras logout", "Owner A", "POST", "/auth/refresh", 401, r)
    # BL-36: cerrar sesión invalida al momento el access token emitido antes.
    r = oa.req("GET", "/users/me")
    record("API-AUTH-20", "Access token anterior al logout", "Owner A", "GET", "/users/me", 401, r)

    with open(OUT, "w", encoding="utf-8") as f:
        json.dump({"results": RESULTS, "context": CTXDATA}, f, ensure_ascii=False, indent=2)
    total = len(RESULTS)
    fails = [x for x in RESULTS if x["status"] == "FAIL"]
    known = [x for x in RESULTS if x["status"] == "KNOWN"]
    print(f"\nTOTAL {total} · PASS {total - len(fails) - len(known)} · KNOWN {len(known)} · FAIL {len(fails)} · resultados en {OUT}")
    if fails:
        sys.exit(1)


def tail_only():
    """QA_ONLY=tail: repite solo el bloque final con las cuentas ya creadas por una ejecución previa."""
    cs = {}
    for k, e in (("oa", "owner.a@zezame.test"), ("ea", "employee.a@zezame.test"), ("ma", "manager.a@zezame.test"), ("ob", "owner.b@zezame.test")):
        cs[k] = Client(e)
        login(cs[k], e)
    security_tail(cs["oa"], cs["ea"], cs["ma"], cs["ob"])


if __name__ == "__main__":
    if os.environ.get("QA_ONLY") == "tail":
        tail_only()
    else:
        main()
