# InterviewOverlay

## English

InterviewOverlay transcribes computer audio and displays AI-generated interview and coding answers in a desktop overlay.

### Quick start

Build from the repository root with the .NET 8 SDK:

```powershell
powershell -ExecutionPolicy Bypass -File .\InterviewOverlay\Build-Windows.ps1
$env:ANTHROPIC_API_KEY = "your-Anthropic-API-key"
.\Start InterviewOverlay.cmd
```

The voice feature listens to computer playback, not the microphone. Keep your API key private. See [the full guide](InterviewOverlay/README.md) for setup details.

### Hotkeys

| Shortcut | Action |
| --- | --- |
| Ctrl+Alt+V | Start or stop listening to computer audio |
| Ctrl+Alt+A | Request an answer from the latest transcript |
| Ctrl+Alt+S | Capture screen text; in voice mode, request a screen follow-up |
| Ctrl+Alt+D | Generate an answer using captured screen context |
| Ctrl+Alt+R | Start or stop automatic screen capture |
| Ctrl+Alt+H | Show or hide the overlay |
| Ctrl+Alt+C | Archive the current session and start a new one |
| Ctrl+Alt+M | Move the overlay; use Ctrl+Alt+P if M is unavailable |
| Ctrl+Alt+Up / Down | Scroll vertically through answers |
| Ctrl+Alt+Left / Right | Scroll horizontally |
| Ctrl+Alt+PageUp / PageDown | View the previous or next answer |
| Ctrl+Alt+End | Return to the latest answer |
| Ctrl+Alt+E | Export completed Q&A and transcript |

## Español

InterviewOverlay transcribe el audio del equipo y muestra respuestas de IA para entrevistas y tareas de programación en una ventana superpuesta.

### Inicio rápido

Compila desde la raíz del repositorio con el SDK de .NET 8:

```powershell
powershell -ExecutionPolicy Bypass -File .\InterviewOverlay\Build-Windows.ps1
$env:ANTHROPIC_API_KEY = "tu-clave-de-Anthropic"
.\Start InterviewOverlay.cmd
```

La función de voz escucha el audio que reproduce el equipo, no el micrófono. Mantén privada tu clave de API. Consulta [la guía completa](InterviewOverlay/README.md) para ver la configuración.

### Atajos de teclado

| Atajo | Acción |
| --- | --- |
| Ctrl+Alt+V | Iniciar o detener la escucha del audio del equipo |
| Ctrl+Alt+A | Solicitar una respuesta con la última transcripción |
| Ctrl+Alt+S | Capturar texto de la pantalla; en modo de voz, pedir seguimiento |
| Ctrl+Alt+D | Generar una respuesta con el contexto capturado de la pantalla |
| Ctrl+Alt+R | Iniciar o detener la captura automática de pantalla |
| Ctrl+Alt+H | Mostrar u ocultar la ventana superpuesta |
| Ctrl+Alt+C | Archivar la sesión actual e iniciar una nueva |
| Ctrl+Alt+M | Cambiar la posición; usa Ctrl+Alt+P si M no está disponible |
| Ctrl+Alt+Up / Down | Desplazarse verticalmente por las respuestas |
| Ctrl+Alt+Left / Right | Desplazarse horizontalmente |
| Ctrl+Alt+PageUp / PageDown | Ver la respuesta anterior o siguiente |
| Ctrl+Alt+End | Volver a la respuesta más reciente |
| Ctrl+Alt+E | Exportar las respuestas completadas y la transcripción |
