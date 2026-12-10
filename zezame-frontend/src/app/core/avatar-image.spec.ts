import { avatarProblem, centeredSquare, squareAvatar } from './avatar-image';

describe('Preparación de la foto de perfil (BL-34)', () => {
  const file = (type: string, size = 10) => new File([new Uint8Array(size)], 'foto', { type });

  it('solo admite JPG, PNG o WebP de hasta 10 MB', () => {
    expect(avatarProblem(file('image/jpeg'))).toBeNull();
    expect(avatarProblem(file('image/webp'))).toBeNull();
    expect(avatarProblem(file('image/gif'))).toContain('JPG, PNG o WebP');
    expect(avatarProblem(file('image/svg+xml'))).toContain('JPG, PNG o WebP');
    expect(avatarProblem(file('image/png', 10 * 1024 * 1024 + 1))).toContain('10 MB');
  });

  it('recorta un cuadrado centrado', () => {
    expect(centeredSquare(400, 200)).toEqual({ sx: 100, sy: 0, side: 200 });
    expect(centeredSquare(300, 900)).toEqual({ sx: 0, sy: 300, side: 300 });
  });

  it('devuelve una imagen cuadrada nueva, sin agrandar las pequeñas', async () => {
    const canvas = document.createElement('canvas');
    canvas.width = 120;
    canvas.height = 60;
    canvas.getContext('2d')!.fillRect(0, 0, 120, 60);
    const png = await new Promise<Blob>((r) => canvas.toBlob((b) => r(b!), 'image/png'));
    const out = await squareAvatar(new File([png], 'foto.png', { type: 'image/png' }));
    const bitmap = await createImageBitmap(out);
    expect(bitmap.width).toBe(60);
    expect(bitmap.height).toBe(60);
    expect(['image/webp', 'image/png']).toContain(out.type);
  });
});
