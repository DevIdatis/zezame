/** BL-34: preparación de la foto de perfil en el navegador. */

/** Tipos admitidos al elegir la foto (el servidor vuelve a comprobarlo por su contenido). */
export const AVATAR_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
/** Tamaño máximo de la foto original; la que se sube es mucho menor. */
export const AVATAR_MAX_ORIGINAL = 10 * 1024 * 1024;
/** Lado de la foto que se guarda. */
export const AVATAR_SIZE = 512;

/** Comprueba la foto elegida. Devuelve el motivo si no vale. */
export function avatarProblem(file: File): string | null {
  if (!AVATAR_TYPES.includes(file.type)) return 'La foto debe ser JPG, PNG o WebP.';
  if (file.size > AVATAR_MAX_ORIGINAL) return 'La foto ocupa más de 10 MB.';
  return null;
}

/** Lado y origen del recorte cuadrado centrado. */
export function centeredSquare(width: number, height: number): { sx: number; sy: number; side: number } {
  const side = Math.min(width, height);
  return { sx: Math.round((width - side) / 2), sy: Math.round((height - side) / 2), side };
}

/**
 * Recorta la foto a un cuadrado centrado, la reduce a 512 px y la vuelve a codificar
 * (WebP, o PNG si el navegador no sabe). Al redibujarla se pierden los metadatos (EXIF, GPS)
 * y se respeta la orientación con la que se hizo.
 */
export async function squareAvatar(file: File, size = AVATAR_SIZE): Promise<Blob> {
  const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' });
  try {
    const { sx, sy, side } = centeredSquare(bitmap.width, bitmap.height);
    const out = Math.min(size, side);
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = out;
    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('Sin canvas');
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(bitmap, sx, sy, side, side, 0, 0, out, out);
    return await new Promise<Blob>((resolve, reject) =>
      canvas.toBlob((b) => (b ? resolve(b) : reject(new Error('No se pudo codificar'))), 'image/webp', 0.85),
    );
  } finally {
    bitmap.close();
  }
}
