import { Component } from '@angular/core';
import {
  LucideAngularModule,
  Timer,
  BarChart3,
  Users,
  Smartphone,
  Shield,
  Palette,
  Bell,
  LucideIconData,
  Zap,
} from 'lucide-angular';

interface Feature {
  icon: LucideIconData;
  title: string;
  description: string;
  color: string;
  bgColor: string;
}

@Component({
  selector: 'app-feature-section',
  imports: [LucideAngularModule],
  templateUrl: './feature-section.html',
  styleUrl: './feature-section.scss',
})
export class FeatureSection {
  Zap = Zap;
  features: Feature[] = [
    {
      icon: Timer,
      title: 'Temporizador con un clic',
      description: 'Inicia, pausa y detén la jornada, o añade horas a mano cuando se te olvide.',
      color: 'text-primary',
      bgColor: 'bg-primary/10',
    },
    {
      icon: BarChart3,
      title: 'Reportes visuales',
      description: 'Horas por día, semana y proyecto, con informes por persona y rango de fechas.',
      color: 'text-secondary',
      bgColor: 'bg-secondary/10',
    },
    {
      icon: Users,
      title: 'Para todo el equipo',
      description: 'Invita a tu equipo con roles (propietario, administrador, responsable y empleado).',
      color: 'text-purple',
      bgColor: 'bg-purple/10',
    },
    {
      icon: Smartphone,
      title: 'En el navegador o como app',
      description: 'Funciona en el ordenador, la tablet o el móvil, y puedes instalarla en la pantalla de inicio.',
      color: 'text-cyan',
      bgColor: 'bg-cyan/10',
    },
    {
      icon: Zap,
      title: 'En tiempo real',
      description: 'El temporizador se sincroniza al instante entre tus pestañas y dispositivos.',
      color: 'text-yellow',
      bgColor: 'bg-yellow/10',
    },
    {
      icon: Shield,
      title: 'Seguro',
      description: 'Conexión cifrada, contraseñas protegidas y bloqueo ante intentos de acceso repetidos.',
      color: 'text-lime',
      bgColor: 'bg-lime/10',
    },
    {
      icon: Palette,
      title: 'Personalizable',
      description: 'Tema claro, oscuro o el de tu sistema, y tu foto de perfil.',
      color: 'text-coral',
      bgColor: 'bg-coral/10',
    },
    {
      icon: Bell,
      title: 'Correcciones con historial',
      description: 'Corrige o borra registros indicando el motivo; cada cambio queda registrado.',
      color: 'text-purple',
      bgColor: 'bg-purple/10',
    },
  ];
}
