/**
 * Datos del titular que aparecen en las páginas legales.
 *
 * BORRADOR: los valores entre corchetes están pendientes. Rellénalos (y haz revisar los
 * textos por la asesoría) antes de abrir la venta. Mientras quede alguno, las páginas
 * legales muestran un aviso de «borrador».
 */
export const LEGAL_INFO = {
  /** Nombre comercial del servicio. */
  brand: 'Zezame',
  /** Razón social o nombre y apellidos del titular. */
  companyName: '[RAZÓN SOCIAL]',
  /** NIF/CIF. */
  taxId: '[NIF]',
  /** Domicilio social completo. */
  address: '[DOMICILIO SOCIAL]',
  /** Datos del Registro Mercantil (si es sociedad) o «No aplica». */
  registry: '[DATOS DEL REGISTRO MERCANTIL]',
  /** Email de contacto general y para ejercer derechos de protección de datos. */
  contactEmail: '[EMAIL DE CONTACTO]',
  /** Delegado de protección de datos, si se designa, o «No designado». */
  dpo: '[DELEGADO DE PROTECCIÓN DE DATOS O «NO DESIGNADO»]',
  /** Proveedor de alojamiento de la aplicación y de la base de datos, y país. */
  hosting: '[PROVEEDOR DE ALOJAMIENTO Y PAÍS]',
  /** Juzgados competentes para empresas (los consumidores conservan su fuero). */
  jurisdiction: '[CIUDAD DE LOS JUZGADOS]',
  /** Fecha de la última actualización de los textos. */
  lastUpdated: '[FECHA DE ÚLTIMA ACTUALIZACIÓN]',
} as const;

/** true mientras quede algún dato pendiente. */
export const LEGAL_DRAFT = Object.values(LEGAL_INFO).some((v) => v.startsWith('['));
