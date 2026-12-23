<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/header-dark.png" />
  <img src="docs/images/header-light.png" alt="BatTray — Your devices. One glance." width="296" />
</picture>

🌐 [English](README.md) · **Español**

BatTray muestra el nivel de batería de tus periféricos inalámbricos (ratón, teclado, auriculares, auriculares de
botón, mandos…) directamente en la barra de tareas de Windows: el icono del dispositivo junto a su porcentaje.

**Bluetooth y 2,4 GHz, en un solo lugar.** Windows solo muestra la batería de algunos dispositivos Bluetooth, y los
receptores USB de 2,4 GHz (dongles) no tienen un estándar de batería común: cada marca usa su propio protocolo, que
normalmente solo lee su propia app. BatTray lee los dos: dispositivos Bluetooth y receptores de 2,4 GHz de más de 70
protocolos y marcas, sin instalar el software del fabricante. ¿Falta tu dispositivo? [Cuéntanoslo](#tu-dispositivo-no-aparece).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/showcase-dark.png" />
  <img src="docs/images/showcase-light.png" alt="BatTray: panel de detalle con gráfico de 7 días y menú agrupado en Bluetooth y 2,4 GHz" />
</picture>

<details>
<summary><b>Verla en acción</b> (widget, panel, menú y ajustes, en claro y oscuro)</summary>

![Demo de BatTray](docs/images/demo.gif)
</details>

## Funciones
- **Widget en la barra de tareas** con el icono y el porcentaje de cada dispositivo (verde / ámbar / rojo),
  en la barra de cada monitor. Si no hay sitio, se ocultan primero los que tienen más batería; nunca tapa
  los botones de las apps.<br>
  <img src="docs/images/features/widget.png" width="113" alt="Widget en la barra de tareas" />
- **Panel de detalle** (clic izquierdo en el widget o en el icono de la bandeja, o **Ctrl+Alt+B**): todos los
  dispositivos con barra de nivel, estado de carga, última lectura, origen y un **gráfico de los últimos 7 días**.<br>
  <img src="docs/images/features/panel-es.png" width="300" alt="Panel de detalle" />
- **Estimación por tiempo de uso** para dispositivos que nunca envían su batería (muchos auriculares y ratones
  económicos): BatTray cuenta cuánto los usas y muestra una estimación como `~62%`.<br>
  <img src="docs/images/features/estimates.png" width="155" alt="Niveles estimados" />
- **Alertas de batería baja**: una notificación de Windows por descarga cuando un dispositivo llega al nivel crítico,
  o a su propio nivel (cada dispositivo puede tener uno distinto, o ninguno).<br>
  <img src="docs/images/features/notify-low-es.png" width="364" alt="Notificación de batería baja" />
- **Aviso de carga completa**: te avisa cuando un dispositivo llega al 100 % para que lo desconectes.<br>
  <img src="docs/images/features/notify-full-es.png" width="364" alt="Notificación de carga completa" />
- **A tu gusto**: elige el orden de los dispositivos, muestra el porcentaje siempre, solo cuando es bajo o nunca
  (solo iconos), y elige elementos pequeños, normales o grandes.<br>
  <img src="docs/images/features/layout-es.png" width="267" alt="Porcentaje siempre, solo si está baja, solo iconos, pequeño" />
- **Icono y menú en la bandeja** (clic derecho), agrupados en **Bluetooth**, **2,4 GHz (receptor USB)** y **Mandos**.<br>
  <img src="docs/images/features/menu-es.png" width="263" alt="Menú de BatTray" />
- **Español e inglés**: sigue el idioma de Windows, o elige uno en Ajustes.<br>
  <img src="docs/images/features/languages.png" width="360" alt="Menú en inglés y en español" />
- **Tema claro y oscuro** en menús y ventanas (sigue a Windows o el que elijas); cualquier escalado DPI, barra que
  se oculta sola, apps a pantalla completa y reinicios del Explorador.<br>
  <img src="docs/images/features/theme.png" width="480" alt="Tema claro y oscuro" />
- **Actualización con un clic**: cuando sale una versión nueva (comprobación opcional), BatTray descarga el
  instalador desde GitHub, lo verifica y lo instala. **Informar de un problema** con un clic.<br>
  <img src="docs/images/features/update-es.png" width="400" alt="Ventana de actualización" />

## Instalación
**[Descarga el último instalador](https://github.com/koratsolutions-code/BatTray/releases/latest)** y ejecuta
`BatTray-Setup-<versión>.msi`. Se instala **por usuario** (sin permisos de administrador)
en `%LocalAppData%\Programs\BatTray`, crea un acceso en el menú Inicio y arranca BatTray. Se desinstala desde
*Configuración › Aplicaciones*; el desinstalador también quita el inicio con Windows.

El instalador incluye una **guía de usuario** (menú Inicio → *BatTray User Guide*, o *User guide* en el menú de
BatTray). Si Windows muestra *"Windows protegió su PC"*, pulsa **Más información → Ejecutar de todas formas**:
el instalador aún no está firmado digitalmente (ver la [política de firma de código](#code-signing-policy-política-de-firma-de-código)).

## Dispositivos soportados
Más de 70 protocolos que cubren cientos de modelos. La mayoría de los protocolos de 2,4 GHz se han implementado a partir de
documentación pública y ningún usuario de BatTray los ha confirmado todavía: si el tuyo funciona (o no), cuéntanoslo.

| Origen | Dispositivos |
|---|---|
| Bluetooth LE | Ratones, teclados, auriculares y mandos modernos (servicio de batería GATT) |
| Bluetooth (Windows) | Auriculares clásicos y cualquier dispositivo cuya batería muestre Windows en Configuración |
| Auriculares de botón | **Apple AirPods / Beats** y auriculares **Google Fast Pair** (Pixel Buds, Jabra Elite, muchos Sony / JBL / Bose), leídos de sus emisiones Bluetooth; **Samsung Galaxy Buds** y **Nothing / CMF** por su servicio Bluetooth: izquierdo, derecho y estuche |
| Mandos | Xbox (USB, adaptador, Bluetooth), DualShock 4, DualSense / Edge, Switch Pro y compatibles (también los mandos de SNES, N64 y Mega Drive para Switch con su cable), 8BitDo (Ultimate, Pro 2/3, SN30/SF30 Pro), GameSir (Nova, Cyclone 2, Cyclone Pro por Bluetooth), Flydigi (Vader 5 Pro, Apex 5), Steam Controller, BEITONG |
| HeadsetControl | Todos los auriculares que soporta [HeadsetControl](https://github.com/Sapd/HeadsetControl), si lo instalas tú (junto a BatTray.exe o en `%LocalAppData%\Programs\HeadsetControl`) |
| Receptores USB (2,4 GHz) | Ver abajo |

### Receptores de 2,4 GHz y dispositivos USB
A diferencia de Bluetooth, los receptores de 2,4 GHz no tienen un estándar de batería común: cada fabricante usa su
propio protocolo.

| Categoría | Marcas y modelos |
|---|---|
| Grandes marcas | **Logitech** (Unifying, Bolt, Lightspeed, auriculares G, dispositivos HID++ 1.0 antiguos), **Razer** (ratones y teclados inalámbricos; BlackShark V2 HyperSpeed / V2 Pro / V3 X, Kraken V4, Barracuda X 2021 / X Chroma), **SteelSeries** (Arctis 1/7/9/Pro/Nova 3P/5/7/Pro/Elite, Aerox, Prime, Rival, Apex Pro TKL Wireless Gen 3), **Corsair** (Void/HS, dispositivos Bragi, Sabre V2 Pro), **HyperX** (Cloud Flight / Flight S / Alpha / II / II Core / III / III S / Stinger 2 / Stinger 3 / Stinger Core / Mix 2, Pulsefire Haste 2 / Haste 2 S / Mini / Saga Pro), **ASTRO** A50 / A20, **Audeze** Maxwell, **Sony INZONE** H9 II / H5 / Buds, **Keychron** (Ultra-Link, receptores 1K y 4K, Nape Pro) |
| Ratones gaming | Glorious, Hitscan, G-Wolves, WLMouse, LAMZU, Arbiter, Pulsar (X2 V2, X2 V3, X2 CrazyLight, XS-1), ATK / VXE (también los dongles Nano), VGN, Scyrox, Endgame Gear, Ninjutso, Sprime, ZOWIE, VAXEE, Finalmouse, ASUS ROG / TUF / TX, MSI, Cooler Master, Fantech, Machenike, Incott, EWEADN, Niceboy, Redragon, HECATE, Zenith, Chimera, Darmoshark, Rapoo VT, Ajazz AJ179 / AJ139, Delux, Motospeed, Attack Shark, Inphic, FURYCUBE, ARDOR, Taidu, Zaopin, Dareu, Sharkoon, HATOR, Cougar, Teevolution, GravaStar, Dark Project, Kysona, Red Square, Waizowl, IPI, iRocks, IO, MAMBASNAKE, CRDRAKO, LunaFury |
| Teclados | MonsGeek, Akko, teclados con chip RongYuan (Attack Shark, AJAZZ, MSI…), AULA, MCHOSE, Royal Kludge, CHERRY, NuPhy, EPOMAKER, URX / EVO80 (VIA), teclados con chip Semico, Redragon, ATK / VGN / VXE, iLovBee |
| Auriculares | Razer, ASTRO, SteelSeries, HyperX, Corsair, Audeze, Sony INZONE, JBL Quantum, Jabra, AKG N9 Hybrid, ENDORFY Viro, NZXT Lift, Fractal Scape, MOONDROP GM01, MAONO PD200W, DARKRIM, Skullcandy PLYR, MCHOSE, ATK, VGN, Alienware AW920H |
| Cualquier otro | Receptores que siguen la especificación HID de batería |

No soportados (necesitan comandos que no son de solo lectura, así que BatTray no los envía): Logitech G435, Razer
BlackShark V2 Pro 2023 / V3 / otros Barracuda, Turtle Beach Stealth 700 Gen 3, Poly BT600, RAWM, teclados PMO / WOBKEY.

### ¿Tu dispositivo no aparece?
La mayoría de los dispositivos nuevos se pueden añadir a partir de un informe de diagnóstico: incluye los
identificadores USB y la estructura HID del receptor, que es lo necesario para añadir su protocolo.

1. Conecta el receptor y enciende el dispositivo (mueve el ratón o pulsa una tecla para que no esté dormido).
2. Clic derecho en BatTray → **Informar de un problema…** (o *Ajustes → Guardar informe de diagnóstico…*). BatTray
   guarda el informe, lo muestra en el Explorador y abre una incidencia de GitHub ya rellenada.
3. Escribe la **marca y el modelo** del dispositivo, y qué muestra BatTray (nada, "sin datos de batería" o un nivel
   incorrecto).
4. Arrastra el informe a la incidencia y envíala. **¿No tienes cuenta de GitHub?** Envíalo por correo a
   [koratsolutions@gmail.com](mailto:koratsolutions@gmail.com?subject=BatTray%20dispositivo).
5. Mientras tanto puedes seguir viendo su batería: en el menú, dentro de **2,4 GHz**, **fija el nivel a mano** o
   **estímalo por tiempo de uso**.

Cuando se añade el soporte, llega en la siguiente versión (BatTray la ofrece como actualización con un clic). Algunos
receptores nunca envían la batería al PC; con esos solo se puede usar un nivel fijo o estimado. El informe contiene
nombres de dispositivos, modelos e identificadores USB, nada personal; puedes revisarlo antes de enviarlo.

### Confirmados por usuarios
Dispositivos que alguien ha comprobado con BatTray. **¿El tuyo funciona?**
[Cuéntanoslo](https://github.com/koratsolutions-code/BatTray/issues/new?template=device-works.yml) y lo añadimos aquí, con
tu nombre si quieres. **¿No funciona?**
[Envía un informe de diagnóstico](https://github.com/koratsolutions-code/BatTray/issues/new?template=device-not-working.yml)
e intentaremos añadirlo.

**¿No tienes cuenta de GitHub?** Escribe a [koratsolutions@gmail.com](mailto:koratsolutions@gmail.com?subject=BatTray%20dispositivo)
con la marca y el modelo del dispositivo, lo que muestra BatTray y el informe de diagnóstico (clic derecho en BatTray →
**Informar de un problema…**, o *Ajustes → Guardar informe de diagnóstico…*). También sirve para contarnos que tu
dispositivo funciona.

| Dispositivo | Conexión | Batería | Confirmado por | Versión |
|---|---|---|---|---|
| Auriculares Ozeino OW810 | Bluetooth | ✅ Leída (Bluetooth de Windows) | Korat Solutions | 1.0 |
| Auriculares Ozeino OW810 | Dongle de 2,4 GHz (`3206:0861`) | 〰️ Estimada por uso: el dongle no envía la batería | Korat Solutions | 1.0 |
| Ratón Klip Xtreme Orbix KMW500 | Receptor de 2,4 GHz (`3151:1025`) | ✍️ Nivel fijado a mano: el receptor no envía la batería | Korat Solutions | 1.0 |

✅ leída del dispositivo · 〰️ estimada por uso · ✍️ fijada a mano · ❌ no soportado

**Seguridad:** solo se envían consultas de lectura, y solo a receptores que un protocolo reconoce con certeza.
Nunca se usan comandos que cambien ajustes o el modo del dongle. A los receptores no reconocidos nunca se les
escribe nada; usa **Informar de un problema…** (o *Ajustes → Guardar informe de diagnóstico…*) para registrar
su estructura HID y poder añadirlos.

**Privacidad:** BatTray solo se conecta a GitHub: para la comprobación diaria opcional de actualizaciones (una
consulta anónima del número de la última versión; se desactiva en Ajustes) y, cuando eliges instalar una
actualización, para descargarla. No se envía nada sobre ti ni tus dispositivos. El historial de batería se queda en
tu PC.

> Los protocolos de Razer, SteelSeries, Corsair, HyperX, PlayStation, Aurora, MonsGeek/Akko, Keychron, Rapoo,
> Ajazz, Darmoshark y MCHOSE están implementados a partir de
> documentación pública y drivers de código abierto y cubiertos con tests, pero aún no se han verificado con hardware real.

## Menú
Haz clic derecho en el widget o en el icono de BatTray del área de notificación. Los dispositivos se agrupan por
conexión: **Bluetooth**, **2,4 GHz (receptor USB)** y **Mandos**.
- **Cada dispositivo** aparece con su nivel: desmárcalo para ocultarlo de la barra.
- **Los receptores USB que no envían batería** aparecen en *2,4 GHz* con un submenú (ver abajo), o puedes elegir
  **Ocultar este receptor**; por ejemplo, el dongle de un teclado que usas por Bluetooth. Los ocultos se pueden
  volver a mostrar desde *Receptores ocultos*. Los dispositivos internos con cable (como el teclado de un portátil)
  nunca se listan.
- **Personalizar dispositivos…**: cambia el nombre de cualquier dispositivo y elige su icono del set incluido
  (ratón, teclado, auricular, auriculares de botón, altavoz, micrófono, mando, trackball, lápiz, teléfono, tablet,
  reloj, batería, Bluetooth) o sube tu propia imagen (PNG, JPG, BMP, GIF o ICO; se reduce a 64×64 y se guarda en
  la carpeta de ajustes de BatTray). Arrastra los dispositivos (o usa las flechas) para elegir su **orden en la
  barra**, y elige el **aviso de batería baja** de cada uno: el nivel general, uno propio o ninguno.
- **Actualización disponible** (cuando la hay): abre una ventana que descarga el nuevo instalador desde los
  releases de GitHub de este proyecto, comprueba que su tamaño y su SHA-256 coinciden con los publicados por
  GitHub y lo instala.
- **Ajustes…**: ver abajo.
- **Informar de un problema…**: guarda un informe de diagnóstico, lo muestra en el Explorador y abre una incidencia
  de GitHub ya rellenada.
- **Guía de usuario** y **Acerca de BatTray** (versión, licencia y enlaces a [koratsolutions.dev](https://koratsolutions.dev), nuestro correo de contacto y las redes sociales de Korat Solutions).

## Ajustes
Tres pestañas; los cambios se aplican al momento.

| Pestaña | Ajuste | Por defecto |
|---|---|---|
| Batería | Nivel bajo (ámbar) / nivel crítico (rojo) | por debajo del 30 % / del 15 % |
| Batería | Avisarme cuando un dispositivo llegue al nivel crítico | activado |
| Batería | Avisarme cuando un dispositivo termine de cargar | activado |
| Batería | Guardar 7 días de historial y mostrarlo como gráfico (al desactivarlo se borra) | activado |
| Barra de tareas | Porcentaje junto a cada icono: siempre / solo por debajo de un nivel / nunca (solo iconos) | siempre |
| Barra de tareas | Tamaño: pequeño / normal / grande | normal |
| Barra de tareas | Ordenar, renombrar y cambiar iconos… (abre Personalizar dispositivos) | — |
| Barra de tareas | Mostrar en la barra de cada monitor | activado |
| General | Idioma | igual que Windows (español o inglés) |
| General | Menús y ventanas (tema) | igual que Windows (claro u oscuro) |
| General | Iniciar con Windows | activado al instalar |
| General | Abrir el panel con un atajo de teclado (haz clic en el cuadro y pulsa las teclas nuevas para cambiarlo) | activado, Ctrl+Alt+B |
| General | Buscar nuevas versiones una vez al día | activado |

Los ajustes se guardan en `%AppData%\KoratSolutions\BatTray\settings.json` y el historial en `history.json` en la
misma carpeta; los registros en `%LocalAppData%\KoratSolutions\BatTray\logs`.

### Dispositivos sin datos de batería
Algunos dispositivos no envían su nivel de batería al PC, así que nada puede leerlo. Sus receptores aparecen en
el menú dentro de **2,4 GHz**, marcados como *sin datos de batería*, con dos opciones:

- **Fijar nivel manualmente**: elige 100 / 75 / 50 / 25 % u *Otro…*. El nivel se queda fijo hasta que lo cambies.
- **Estimar por tiempo de uso**: indica la autonomía (horas de uso con una carga completa, según el manual) y la carga
  actual. A partir de ahí:
  - Un auricular cuenta como en uso mientras suena audio por él y durante los 10 minutos siguientes.
  - Un ratón o teclado cuenta como en uso mientras lo usas y durante los 10 minutos siguientes.

Ambos se muestran con `~` (por ejemplo `~62%`). El submenú de cada dispositivo tiene **Ajustar nivel actual**,
**Lo acabo de cargar**, el cambio entre los dos modos (**Estimar por tiempo de uso** / **Nivel fijo**) y **Quitar**.

La estimación es una aproximación: la batería real depende del volumen, las luces y la edad de la batería.
Las estimaciones se guardan en `%AppData%\KoratSolutions\BatTray\estimates.json`.


## Code signing policy (política de firma de código)
Los instaladores de BatTray **aún no están firmados digitalmente**, por eso Windows puede mostrar un aviso al
ejecutarlos. Cada release publica el SHA-256 de su instalador, y BatTray lo comprueba antes de instalar una
actualización. Además, cada cambio se compila y se prueba de forma abierta con el
[workflow Build](.github/workflows/build.yml) de GitHub Actions.

- Autores y revisores: [Korat Solutions](https://github.com/koratsolutions-code)
- Aprobadores: [Korat Solutions](https://github.com/koratsolutions-code)

Todo cambio de fuera del equipo (pull requests) se revisa antes de integrarlo, y cada release se aprueba a
mano.

**Privacidad:** este programa no transfiere información a otros sistemas en red salvo que lo pida expresamente el
usuario o la persona que lo instala o lo usa. La única excepción es la comprobación opcional de actualizaciones:
una consulta anónima a GitHub del número de la última versión, que se desactiva en Ajustes. La descarga de una
actualización e *Informar de un problema…* solo ocurren cuando tú lo eliges.

## Licencia
[MIT](LICENSE) © 2026 Korat Solutions.
