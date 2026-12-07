## Descargar

- **Windows 10 u 11 (64 bits):** [Prisma-Windows.zip](https://github.com/WeiAnnStudio/prisma-video-player/releases/download/v{{VERSION}}/Prisma-Windows.zip)
- **Mac (macOS 15 o posterior; el AV1 solo en Macs con chip Apple):** [Prisma-Mac.zip](https://github.com/WeiAnnStudio/prisma-video-player/releases/download/v{{VERSION}}/Prisma-Mac.zip)

### Windows

Descomprime el zip en una carpeta propia, por ejemplo `Documentos\Prisma`, y abre `Prisma.exe`. Prisma no está firmado digitalmente: si Windows SmartScreen avisa la primera vez, pulsa «Más información» y «Ejecutar de todas formas».

Si ya tenías Prisma, sustituye la carpeta por la nueva y conserva tu carpeta `datos`: ahí están tus notas y preferencias.

### Mac

Abre el zip y arrastra **Prisma.app** a la carpeta **Aplicaciones**. Prisma no está firmado por Apple, así que la primera vez macOS lo bloquea:

1. Abre Prisma y, en el aviso, pulsa «Aceptar».
2. Ve a Ajustes del Sistema > Privacidad y seguridad, baja hasta el mensaje sobre Prisma y pulsa «Abrir igualmente».
3. Confirma con tu contraseña del Mac. Solo hace falta una vez.

### Novedades de la versión {{VERSION}}

- Forma de onda y picómetro bajo el vídeo (W y P), cada uno se muestra u oculta por separado.
- Al avanzar fotograma a fotograma (← / →) se oye el audio de ese fotograma.
- In y Out (I y O) para repetir un tramo en bucle; Alt+X / ⌥X los quita.
- Guías de seguridad (acción 93 %, títulos 90 %) y cruz de centro sobre la imagen (G).
- Transcripción en el propio equipo (T) para buscar palabras y saltar a cada frase. Windows: whisper.cpp y el modelo Whisper «small», que se descargan una sola vez (unos 490 MB) y solo si lo aceptas. Mac: reconocimiento de voz de Apple, sin conexión.
- Notas: el código de tiempo se puede editar o llevar al cabezal; se pasa a la nota anterior o siguiente sin cerrarla; clic derecho para eliminar; los títulos «Nota N» se renumeran solos.
- Código de tiempo: se pueden elegir cifras sueltas o parejas (doble clic).
- Mover el cabezal ya no pausa, y un clic fuera de un cuadro de texto devuelve los atajos al reproductor.

### Huellas SHA-256
