/** @type {import('tailwindcss').Config} */
module.exports = {
  darkMode: ['class'],
  content: [
    './src/**/*.{html,ts}',
  ],
  safelist: [
    'bg-gradient-to-br',
    'bg-gradient-to-r',
    'bg-gradient-to-b',
    'from-yellow-500',
    'to-orange-500',
    'from-green-500',
    'to-emerald-500',
    'hover:shadow-yellow/30',
    'hover:shadow-orange/30',
    'hover:shadow-green/30',
    // Gradientes de proyecto (color viene del backend en runtime)
    'from-coral',
    'from-cyan',
    'from-yellow',
    'from-lime',
    'to-coral',
    'to-cyan',
    'to-yellow',
    'to-lime',
    'from-purple',
    'to-purple',
    'to-amber-500',
    // Colores dinámicos de las tarjetas de estadísticas (bg-{color}/10, text-{color})
    'bg-coral/10',
    'bg-cyan/10',
    'bg-yellow/10',
    'bg-lime/10',
    'text-coral',
    'text-cyan',
    'text-yellow',
    'text-lime',
    // Iconos por tipo en la página de notificaciones
    'bg-purple/10',
    'text-purple',
  ],
  prefix: '',
  theme: {
    container: {
      center: true,
      padding: '2rem',
      screens: {
        '2xl': '1400px',
      },
    },
    extend: {
      fontFamily: {
        sans: ['Inter', 'sans-serif'],
        display: ['Space Grotesk', 'sans-serif'],
      },
      colors: {
        border: 'hsl(var(--border))',
        input: 'hsl(var(--input))',
        ring: 'hsl(var(--ring))',
        background: 'hsl(var(--background))',
        foreground: 'hsl(var(--foreground))',
        primary: {
          DEFAULT: 'hsl(var(--primary))',
          foreground: 'hsl(var(--primary-foreground))',
        },
        secondary: {
          DEFAULT: 'hsl(var(--secondary))',
          foreground: 'hsl(var(--secondary-foreground))',
        },
        destructive: {
          DEFAULT: 'hsl(var(--destructive))',
          foreground: 'hsl(var(--destructive-foreground))',
        },
        muted: {
          DEFAULT: 'hsl(var(--muted))',
          foreground: 'hsl(var(--muted-foreground))',
        },
        accent: {
          DEFAULT: 'hsl(var(--accent))',
          foreground: 'hsl(var(--accent-foreground))',
        },
        popover: {
          DEFAULT: 'hsl(var(--popover))',
          foreground: 'hsl(var(--popover-foreground))',
        },
        card: {
          DEFAULT: 'hsl(var(--card))',
          foreground: 'hsl(var(--card-foreground))',
        },
        coral: {
          DEFAULT: 'hsl(var(--coral))',
          light: 'hsl(var(--coral-light))',
        },
        cyan: {
          DEFAULT: 'hsl(var(--cyan))',
          light: 'hsl(var(--cyan-light))',
        },
        // Botón principal: degradado de petróleo (oscuro → algo más claro), siempre con texto blanco.
        brand: {
          DEFAULT: 'hsl(var(--brand-start))',
          end: 'hsl(var(--brand-end))',
        },
        // Fondo oscuro tras las ventanas (igual en claro y oscuro).
        overlay: 'hsl(var(--overlay))',
        // Estados: éxito y aviso (el error es «destructive»). Legibles en claro y en oscuro.
        success: 'hsl(var(--success))',
        warning: 'hsl(var(--warning))',
        yellow: 'hsl(var(--yellow))',
        purple: 'hsl(var(--purple))',
        lime: 'hsl(var(--lime))',
        sidebar: {
          DEFAULT: 'hsl(var(--sidebar-background))',
          foreground: 'hsl(var(--sidebar-foreground))',
          primary: 'hsl(var(--sidebar-primary))',
          'primary-foreground': 'hsl(var(--sidebar-primary-foreground))',
          accent: 'hsl(var(--sidebar-accent))',
          'accent-foreground': 'hsl(var(--sidebar-accent-foreground))',
          border: 'hsl(var(--sidebar-border))',
          ring: 'hsl(var(--sidebar-ring))',
        },
      },
      borderRadius: {
        lg: 'var(--radius)',
        md: 'calc(var(--radius) - 2px)',
        sm: 'calc(var(--radius) - 4px)',
        xl: '1.5rem',
        '2xl': '2rem',
      },
      keyframes: {
        'accordion-down': {
          from: { height: '0' },
          to: { height: 'var(--radix-accordion-content-height)' },
        },
        'accordion-up': {
          from: { height: 'var(--radix-accordion-content-height)' },
          to: { height: '0' },
        },
      },
      animation: {
        'accordion-down': 'accordion-down 0.2s ease-out',
        'accordion-up': 'accordion-up 0.2s ease-out',
      },
    },
  },
  plugins: [require('tailwindcss-animate')],
};
