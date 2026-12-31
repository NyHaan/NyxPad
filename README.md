<p align="center"><img src="img/portada.png" alt="NyxPad: el mando dibujado con la luz en tres colores" width="100%"></p>

<p align="center">
  <b>Controla tu DualSense de PS5 desde Windows: luces, latencia, batería, drivers y micrófono.</b><br>
  Una sola app, sin instalar nada más.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/NyxPad-1.1-e124ff?style=for-the-badge&labelColor=19191b" alt="NyxPad 1.1">
  <img src="https://img.shields.io/badge/Windows-10_y_11-e124ff?style=for-the-badge&labelColor=19191b" alt="Windows 10 y 11">
  <img src="https://img.shields.io/badge/USB_y_Bluetooth-e124ff?style=for-the-badge&labelColor=19191b" alt="USB y Bluetooth">
  <img src="https://img.shields.io/badge/licencia-MIT-e124ff?style=for-the-badge&labelColor=19191b" alt="Licencia MIT">
</p>

<p align="center">
  <a href="https://github.com/NyHaan/NyxPad/releases/latest"><b>Descargar</b></a> ·
  <a href="#qué-hace"><b>Qué hace</b></a> ·
  <a href="#instalar"><b>Instalar</b></a> ·
  <a href="#compilar"><b>Compilar</b></a>
</p>

NyxPad es una app pequeña para tener el mando a tu gusto en el PC. El nombre viene de Nyx, la diosa griega de la noche.

## Cómo se ve

| Luces | Prueba |
|:---:|:---:|
| <img src="img/luces.png" alt="Página Luces, con la paleta de color y el brillo"> | <img src="img/prueba.png" alt="Página Prueba, con botones, sticks y gatillos pulsados"> |
| El color de la barra, su brillo y las luces de jugador | Cada botón se enciende en el dibujo al pulsarlo |

| Latencia | Opciones |
|:---:|:---:|
| <img src="img/latencia.png" alt="Página Latencia, con los milisegundos entre cada dato"> | <img src="img/opciones.png" alt="Página Opciones, con batería, micrófono y arranque"> |
| Cuánto tarda en llegar cada dato del mando | Batería, micrófono y arranque con Windows |

<p align="center"><img src="img/drivers.png" width="50%" alt="Página Drivers, con el estado de cada parte del mando"><br>Comprueba si Windows reconoce bien cada parte del mando</p>

<sub>Los botones pulsados de las capturas son simulados.</sub>

## Qué hace

| Página | Para qué sirve |
|---|---|
| **Luces** | Color y brillo de la barra, luces de jugador y luz del micrófono. Puede mantener tu color aunque un juego o Steam lo cambien. |
| **Latencia** | Mide en vivo los milisegundos entre dato y dato. Quita el ahorro de energía que Windows aplica al mando y al USB, y lo puede deshacer. |
| **Drivers** | Revisa los drivers del mando, permite reinstalarlos y enlaza el actualizador de firmware de Sony. |
| **Prueba** | Los 19 botones, los sticks, los gatillos, el panel táctil, la inclinación y la vibración. Sirve para ver si un stick se desvía solo. |
| **Opciones** | Batería, micrófono y arranque con Windows. |

- **Batería:** muestra cuánto queda y unas horas estimadas, parpadea en rojo al bajar del 15 % y suaviza las luces por debajo del 30 %.
- **Apagado:** apaga el mando desde la app, o solo si lleva 10 o 15 minutos quieto. Es para Bluetooth.
- **Micrófono:** el botón del mando silencia tu micrófono en todos los programas, no solo en Discord. Con la luz encendida no te oyen.
- **Junto al reloj:** al cerrar la ventana puede seguir en marcha y poner tu color cada vez que conectas el mando.

## Instalar

1. Baja `NyxPad.exe` de la [última versión](https://github.com/NyHaan/NyxPad/releases/latest).
2. Ponlo en una carpeta propia: ahí guarda sus ajustes.
3. Ábrelo y conecta el mando por cable o por Bluetooth. Para emparejarlo, mantén **Create + PS** hasta que la luz parpadee rápido.

Necesita Windows 10 u 11 de 64 bits. No instala drivers propios ni se conecta a internet.

> [!NOTE]
> El programa no está firmado, así que Windows puede avisar la primera vez que lo abras. Si prefieres no fiarte del archivo, compílalo tú: es un solo paso.

Solo pide permiso de administrador para quitar o deshacer el ahorro de energía y para reinstalar drivers. Antes de quitar el ahorro guarda los valores que tenías en `energia-original.ini`; no borres ese archivo si quieres poder deshacerlo.

> [!IMPORTANT]
> Está hecho y probado con **un** DualSense normal en Windows 10. El código también reconoce el DualSense Edge, pero no lo he probado.

## Compilar

No hace falta instalar nada: usa el compilador que ya trae Windows.

```powershell
.\fuente\compilar.cmd
```

Deja `NyxPad.exe` en la carpeta principal.

| Archivo | Qué contiene |
|---|---|
| `Mando.cs` | La comunicación con el mando por HID, USB y Bluetooth |
| `Sistema.cs` | Ajustes guardados, drivers y ahorro de energía |
| `Bateria.cs` | Avisos, tiempo restante y apagado por inactividad |
| `Micro.cs` | El silencio del micrófono en Windows |
| `Nucleo.cs` | Lo que sigue funcionando junto al reloj |
| `App.cs`, `Ventana.xaml` | La ventana y sus páginas |
| `Dibujo.cs`, `Ornamentos.cs`, `Postura.cs` | El mando dibujado, el marco y la inclinación |

## Créditos y licencia

El código se publica con licencia [MIT](LICENSE). No cubre lo que es de otros: las manos, la rama de espinas, el molde del mando y las letras góticas salen de imágenes de sus autores.

NyxPad es un proyecto personal, sin relación con Sony. DualSense y PlayStation son marcas de Sony Interactive Entertainment.
