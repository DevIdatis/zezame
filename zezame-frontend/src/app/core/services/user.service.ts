import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AccountRemoval, Birthday, UpcomingBirthday, ChangePasswordRequest, NotificationPreferences, Profile, UpdateProfileRequest } from '../models';

@Injectable({ providedIn: 'root' })
export class UserService {
  private http = inject(HttpClient);
  private api = environment.apiUrl;

  getMe(): Observable<Profile> {
    return this.http.get<Profile>(`${this.api}/users/me`);
  }

  updateMe(body: UpdateProfileRequest): Observable<Profile> {
    return this.http.put<Profile>(`${this.api}/users/me`, body);
  }

  changePassword(body: ChangePasswordRequest): Observable<void> {
    return this.http.post<void>(`${this.api}/auth/change-password`, body);
  }

  /** BL-38: mi cumpleaños (día y mes). */
  getBirthday(): Observable<Birthday> {
    return this.http.get<Birthday>(`${this.api}/users/me/birthday`);
  }

  setBirthday(month: number, day: number): Observable<Birthday> {
    return this.http.put<Birthday>(`${this.api}/users/me/birthday`, { month, day, consent: true });
  }

  removeBirthday(): Observable<void> {
    return this.http.delete<void>(`${this.api}/users/me/birthday`);
  }

  /** Cumpleaños de mi organización en los próximos 7 días. */
  getUpcomingBirthdays(): Observable<UpcomingBirthday[]> {
    return this.http.get<UpcomingBirthday[]>(`${this.api}/birthdays/upcoming`);
  }

  /** BL-35: qué avisos llegan también por email. */
  getNotificationPreferences(): Observable<NotificationPreferences> {
    return this.http.get<NotificationPreferences>(`${this.api}/users/me/notification-preferences`);
  }

  updateNotificationPreferences(body: NotificationPreferences): Observable<NotificationPreferences> {
    return this.http.put<NotificationPreferences>(`${this.api}/users/me/notification-preferences`, body);
  }

  /** BL-34: sube la foto de perfil (ya recortada y reducida). Devuelve su nueva clave. */
  uploadAvatar(image: Blob, fileName: string): Observable<{ avatarKey: string }> {
    const form = new FormData();
    form.append('file', image, fileName);
    return this.http.put<{ avatarKey: string }>(`${this.api}/users/me/avatar`, form);
  }

  removeAvatar(): Observable<void> {
    return this.http.delete<void>(`${this.api}/users/me/avatar`);
  }

  /** Mis datos personales en JSON (portabilidad, art. 20 RGPD). */
  exportMyData(): Observable<Blob> {
    return this.http.get(`${this.api}/users/me/export`, { responseType: 'blob' });
  }

  /** Darme de baja (supresión, art. 17 RGPD). withCredentials: el backend borra la cookie de sesión. */
  deleteMyAccount(password: string): Observable<AccountRemoval> {
    return this.http.delete<AccountRemoval>(`${this.api}/users/me`, { body: { password }, withCredentials: true });
  }
}
