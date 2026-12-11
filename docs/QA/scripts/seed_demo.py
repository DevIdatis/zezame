"""
Datos de prueba para la verificación manual (docs/QA/GUIA_DE_VERIFICACION.md).

Crea, por la API y como lo haría una persona, dos organizaciones con nombres con tildes, sus
miembros (por invitación), proyectos, tareas, registros de tiempo, una corrección pendiente de
aprobar, un cumpleaños, una invitación pendiente y una persona con cuenta en dos organizaciones
(BL-37). Opcionalmente carga el escenario de cálculo de la auditoría (trabajo y pausas de
noviembre de 2026 con un resultado conocido).

SOLO contra una base de datos de pruebas recién creada: los emails son fijos.

Variables de entorno:
  QA_PASSWORD      Contraseña para TODAS las cuentas (obligatoria; no se guarda en ningún sitio).
  QA_API_LOG       Fichero donde la API escribe el log (obligatorio): de ahí salen los enlaces de
                   las invitaciones, porque la API se arranca con Email__Provider=Log.
  QA_API           URL de la API (por defecto https://localhost:7107/api).
  QA_DB_CONTAINER  Opcional: nombre del contenedor Docker de PostgreSQL para cargar el escenario de
                   cálculo (BL-07/BL-08/BL-13). Con QA_DB_USER y QA_DB_NAME (por defecto zezame y
                   zezame_guia).

Uso (PowerShell, desde la raíz del repositorio):
  $env:QA_PASSWORD = "<contraseña de prueba>"; $env:QA_API_LOG = "api.log"
  python -I docs/QA/scripts/seed_demo.py
"""
import datetime as dt
import json
import os
import re
import ssl
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

API = os.environ.get("QA_API", "https://localhost:7107/api").rstrip("/")
PW = os.environ.get("QA_PASSWORD") or sys.exit("Define QA_PASSWORD (contraseña de prueba para todas las cuentas).")
LOG = os.environ.get("QA_API_LOG") or sys.exit("Define QA_API_LOG (fichero de log de la API, con Email__Provider=Log).")
DB_CONTAINER = os.environ.get("QA_DB_CONTAINER", "")
DB_USER = os.environ.get("QA_DB_USER", "zezame")
DB_NAME = os.environ.get("QA_DB_NAME", "zezame_guia")

# Certificado de desarrollo de ASP.NET: solo para localhost.
CTX = ssl._create_unverified_context() if "localhost" in API or "127.0.0.1" in API else ssl.create_default_context()


def call(method, path, body=None, token=None, expect=(200, 201, 204)):
    """Petición JSON. Reintenta si salta el límite de peticiones de /auth (429)."""
    for _ in range(5):
        headers = {"Content-Type": "application/json; charset=utf-8"}
        if token:
            headers["Authorization"] = "Bearer " + token
        data = json.dumps(body).encode("utf-8") if body is not None else None
        req = urllib.request.Request(API + path, data=data, method=method, headers=headers)
        try:
            with urllib.request.urlopen(req, context=CTX, timeout=60) as res:
                raw = res.read()
                status, payload = res.status, (json.loads(raw) if raw else None)
        except urllib.error.HTTPError as e:
            raw = e.read()
            status = e.code
            try:
                payload = json.loads(raw) if raw else None
            except ValueError:
                payload = raw.decode("utf-8", "replace")
            if status == 429 and "Demasiadas peticiones" in str(payload):
                wait = int(e.headers.get("Retry-After") or 30) + 1
                print(f"   · límite de peticiones de /auth: espero {wait} s (arranca la API con RateLimiting__AuthPermitLimit=200 para evitarlo)")
                time.sleep(wait)
                continue
        except urllib.error.URLError as e:
            sys.exit(f"No se puede conectar con {API}: {e.reason}. ¿Está la API en marcha?")
        if status not in expect:
            message = payload.get("message") if isinstance(payload, dict) else payload
            sys.exit(f"{method} {path} → {status}: {message}")
        return payload
    sys.exit(f"{method} {path}: demasiados 429 seguidos.")


def register(email, full_name, organization):
    return call("POST", "/auth/register",
                {"email": email, "password": PW, "fullName": full_name, "organizationName": organization})


def read_log():
    """El log de la API. Windows PowerShell 5.1 escribe `>` en UTF-16: se reconoce por la marca BOM."""
    data = open(LOG, "rb").read()
    if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
        return data.decode("utf-16", "replace")
    return data.decode("utf-8-sig", "replace")


def invitation_token(email):
    """Último enlace de invitación enviado a ese email, leído del log de la API."""
    for _ in range(20):
        try:
            text = read_log()
        except FileNotFoundError:
            sys.exit(f"No existe {LOG}: arranca la API redirigiendo su salida a ese fichero.")
        # El email sale en el log junto a su enlace; se busca el último bloque de ese destinatario.
        idx = text.rfind(email)
        if idx >= 0:
            match = re.search(r"accept-invitation\?token=([A-Za-z0-9_%\-]+)", text[idx:])
            if match:
                return urllib.parse.unquote(match.group(1))
        time.sleep(0.5)
    sys.exit(f"No encuentro en {LOG} el enlace de invitación de {email}. ¿Arrancaste la API con Email__Provider=Log?")


def invite(inviter_token, email, role, full_name=None, accept=True):
    call("POST", "/invitations", {"email": email, "role": role}, inviter_token)
    if not accept:
        return None
    token = invitation_token(email)
    # Con cuenta en otra organización (BL-37) basta la contraseña actual y el nombre va vacío.
    return call("POST", "/auth/accept-invitation", {"token": token, "fullName": full_name, "password": PW})


def utc(day, hhmm):
    return f"{day.isoformat()}T{hhmm}:00Z"


def manual(token, day, start, end, description, project_id=None, activity_id=None):
    return call("POST", "/timeEntries/createManual", {
        "startTime": utc(day, start), "endTime": utc(day, end), "description": description,
        "projectId": project_id, "activityId": activity_id}, token)


def apply_calculation_scenario():
    """Escenario de la auditoría (§6) para francois.demo: trabajo y pausas con resultado conocido."""
    sql = """
WITH u AS (SELECT id, organizationid FROM users WHERE email='francois.demo@zezame.test')
INSERT INTO time_entries (id, userid, organizationid, starttime, endtime, durationmin, description, type, isdeleted, createdat, updatedat)
SELECT gen_random_uuid(), u.id, u.organizationid, s::timestamptz, e::timestamptz,
       (EXTRACT(EPOCH FROM (e::timestamptz - s::timestamptz))/60)::int, d, t, false, now(), now()
FROM u, (VALUES
 ('2026-11-02 08:00:00+00','2026-11-02 12:00:00+00','Escenario: trabajo 1',0),
 ('2026-11-02 12:00:00+00','2026-11-02 12:30:00+00','Escenario: pausa 1',1),
 ('2026-11-02 12:30:00+00','2026-11-02 14:30:00+00','Escenario: trabajo 2',0),
 ('2026-11-03 07:00:00+00','2026-11-03 10:15:00+00','Escenario: trabajo 3',0),
 ('2026-11-03 10:15:00+00','2026-11-03 10:30:00+00','Escenario: pausa 2',1),
 ('2026-11-10 23:30:00+00','2026-11-11 01:30:00+00','Escenario: trabajo 4 (cruza medianoche)',0)
) v(s,e,d,t);
"""
    try:
        subprocess.run(["docker", "exec", "-i", DB_CONTAINER, "psql", "-v", "ON_ERROR_STOP=1", "-q",
                        "-U", DB_USER, "-d", DB_NAME], input=sql.encode("utf-8"), check=True)
        return True
    except (OSError, subprocess.CalledProcessError) as e:
        print(f"   · no se pudo cargar el escenario de cálculo ({e}); el resto de datos sí está creado.")
        return False


def main():
    today = dt.date.today()
    # Los cinco días laborables anteriores a hoy: así «Esta semana» y «Semana pasada» tienen datos.
    workdays, d = [], today
    while len(workdays) < 5:
        d -= dt.timedelta(days=1)
        if d.weekday() < 5:
            workdays.append(d)
    workdays.reverse()

    print("== Organización A: Núñez Güell Asesores ==")
    owner = register("jose.demo@zezame.test", "José Núñez Güell", "Núñez Güell Asesores")
    admin = invite(owner["token"], "ana.demo@zezame.test", "Admin", "Ana Administradora")
    manager = invite(admin["token"], "inigo.demo@zezame.test", "Manager", "Íñigo Ramírez")
    lucia = invite(admin["token"], "lucia.demo@zezame.test", "Employee", "Lucía Peñalver")
    francois = invite(admin["token"], "francois.demo@zezame.test", "Employee", "François Çelik Müller")
    print("   5 personas (plan Gratis: 5 plazas, la organización queda llena)")

    print("== Organización B: Beta Logística ==")
    bruno = register("bruno.demo@zezame.test", "Bruno Beta", "Beta Logística")
    invite(bruno["token"], "berta.demo@zezame.test", "Employee", "Berta Beta")
    invite(bruno["token"], "pendiente.demo@zezame.test", "Employee", accept=False)
    print("   2 personas y 1 invitación pendiente")

    print("== Persona con cuenta en dos organizaciones (BL-37) ==")
    register("marta.demo@zezame.test", "Marta Consultora", "Gestoría Ñandú")
    invite(bruno["token"], "marta.demo@zezame.test", "Manager", full_name=None)
    print("   marta.demo: Propietaria de Gestoría Ñandú y Responsable en Beta Logística")

    print("== Proyectos, tareas y registros (organización A) ==")
    web = call("POST", "/projects", {"name": "Web corporativa — Ñandú"}, manager["token"])
    navidad = call("POST", "/projects", {"name": "Campaña de Navidad"}, owner["token"])
    people = {p["email"]: p["id"] for p in call("GET", "/reports/people", None, owner["token"])}
    for email in ("lucia.demo@zezame.test", "francois.demo@zezame.test"):
        call("POST", f"/projects/{web['id']}/members/{people[email]}", None, manager["token"])
    portada = call("POST", "/activities", {"name": "Diseño de portada", "description": "Maqueta y banners",
                                          "projectId": web["id"], "emoji": "🎨",
                                          "assignedToId": people["lucia.demo@zezame.test"], "estimatedMinutes": 600},
                   manager["token"])
    call("POST", "/activities", {"name": "Textos y traducciones", "projectId": web["id"], "emoji": "📝",
                                 "assignedToId": people["francois.demo@zezame.test"]}, manager["token"])
    call("POST", "/activities", {"name": "Revisión final", "projectId": web["id"], "emoji": "✅"}, manager["token"])

    for i, day in enumerate(workdays):
        manual(lucia["token"], day, "08:00", "11:30", "Diseño de la portada", web["id"], portada["id"])
        manual(lucia["token"], day, "12:00", "15:15", "Atención a clientes", None if i % 2 else web["id"])
        manual(manager["token"], day, "09:00", "13:00", "Coordinación del proyecto", web["id"])
    manual(owner["token"], workdays[-1], "10:00", "12:00", "Planificación de la campaña", navidad["id"])
    print(f"   2 proyectos, 3 tareas y registros del {workdays[0]:%d/%m} al {workdays[-1]:%d/%m}")

    print("== Aprobación de correcciones (BL-30) ==")
    call("PUT", "/corrections/settings", {"requireApproval": True}, owner["token"])
    pending = call("POST", "/timeEntries/createManual", {
        "startTime": utc(workdays[-1], "16:00"), "endTime": utc(workdays[-1], "17:30"),
        "description": "Reunión con la imprenta", "projectId": web["id"],
        "reason": "Se me olvidó fichar la reunión de la tarde"}, lucia["token"], expect=(200, 202))
    # 202 = queda pendiente de aprobar; 200 = se registró al momento (no debería, con la aprobación activada).
    print("   activada en A; Lucía tiene 1 corrección pendiente"
          if pending is None or (isinstance(pending, dict) and not pending.get("entry"))
          else "   activada en A, pero la entrada se registró al momento: revisa el ajuste")

    print("== Cumpleaños (BL-38) ==")
    soon = today + dt.timedelta(days=2)
    month, day = soon.month, soon.day
    if (month, day) == (2, 29):
        day = 28
    call("PUT", "/users/me/birthday", {"month": month, "day": day, "consent": True}, lucia["token"])
    print(f"   Lucía cumple el {day}/{month} (sale en «Cumpleaños esta semana»)")

    if DB_CONTAINER:
        print("== Escenario de cálculo de la auditoría (noviembre de 2026, francois.demo) ==")
        if apply_calculation_scenario():
            print("   cargado: trabajo 11:15, pausas 0:45, 3 días con trabajo")

    print("""
Listo. Todas las cuentas usan la contraseña de QA_PASSWORD:

  Núñez Güell Asesores (A)   jose.demo      Propietario   José Núñez Güell
                             ana.demo       Administradora Ana Administradora
                             inigo.demo     Responsable   Íñigo Ramírez
                             lucia.demo     Empleada      Lucía Peñalver
                             francois.demo  Empleado      François Çelik Müller
  Beta Logística (B)         bruno.demo     Propietario   Bruno Beta
                             berta.demo     Empleada      Berta Beta
                             marta.demo     Responsable   (también Propietaria de Gestoría Ñandú)
  Invitación pendiente       pendiente.demo@zezame.test (en B)

  Todos los emails acaban en @zezame.test.""")


if __name__ == "__main__":
    main()
