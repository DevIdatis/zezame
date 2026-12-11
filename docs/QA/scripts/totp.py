"""
Código de verificación en dos pasos (TOTP, RFC 6238) para probar BL-32 sin móvil.

Hace lo mismo que una app de autenticación: con la «clave manual» que muestra Zezame al activar la
verificación en dos pasos, imprime el código de 6 cifras de cada momento. Solo para cuentas de
prueba: la clave se pide sin mostrarla y no se guarda en ningún sitio.

Uso:  python -I docs/QA/scripts/totp.py          (pega la clave cuando la pida; Ctrl+C para salir)
"""
import base64
import getpass
import hashlib
import hmac
import struct
import time


def code(secret: bytes, step: int) -> str:
    digest = hmac.new(secret, struct.pack(">Q", step), hashlib.sha1).digest()
    offset = digest[-1] & 0x0F
    value = struct.unpack(">I", digest[offset:offset + 4])[0] & 0x7FFFFFFF
    return f"{value % 1_000_000:06d}"


def main() -> None:
    key = getpass.getpass("Clave manual (se admite con espacios): ").replace(" ", "").upper()
    secret = base64.b32decode(key + "=" * (-len(key) % 8))
    last = None
    try:
        while True:
            now = time.time()
            step = int(now // 30)
            if step != last:
                print(f"{code(secret, step)}   (válido {30 - int(now % 30)} s más)")
                last = step
            time.sleep(1)
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
