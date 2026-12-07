// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Windows.Forms;

namespace Prisma
{
    // El teclado del reproductor: mientras se escribe en un cuadro de texto las letras son texto;
    // un clic en cualquier otra parte de la ventana devuelve los atajos al reproductor, aunque la
    // nota siga abierta sin guardar. Y la lista de atajos de la Ayuda.
    internal sealed partial class PlayerForm
    {
        private const int LeftButtonDown = 0x0201, RightButtonDown = 0x0204, MiddleButtonDown = 0x0207;

        private static Control FocusedControl(ContainerControl container)
        {
            Control control = container.ActiveControl;
            while (control is ContainerControl && ((ContainerControl)control).ActiveControl != null) control = ((ContainerControl)control).ActiveControl;
            return control;
        }

        private bool ActiveControlIsText() { return FocusedControl(this) is TextBoxBase; }

        // Desde PreFilterMessage: un clic fuera del cuadro de texto que tiene el foco se lo quita.
        // El clic sigue su camino (un botón se pulsa igual); solo cambia quién recibe las teclas.
        private void ReleaseTextFocus(ref Message m)
        {
            if (m.Msg != LeftButtonDown && m.Msg != RightButtonDown && m.Msg != MiddleButtonDown) return;
            Control focused = FocusedControl(this);
            if (!(focused is TextBoxBase) || !ContainsFocus) return;
            Control target = Control.FromChildHandle(m.HWnd);
            if (target == null || target is TextBoxBase || target.FindForm() != this) return;
            ActiveControl = null;
        }

        private const string Shortcuts =
            "Ctrl+O   Abrir uno o varios vídeos\r\nCtrl+Mayús+O   Añadir a la lista\r\nEspacio   Reproducir / pausar\r\n" +
            "← / →   Fotograma anterior / siguiente (se oye su audio)\r\nMayús+← / →   Retroceder / avanzar 5 segundos\r\n" +
            "J / K / L   Retroceder / pausar / avanzar\r\nRepite J o L para acelerar hasta 16×; la tecla contraria frena.\r\nMayús+J / L   Revisión a media velocidad\r\n" +
            "I / O   Marcar entrada / salida: el tramo se repite en bucle\r\nMayús+I / Mayús+O   Ir a la entrada / salida\r\nAlt+X   Quitar In y Out\r\n" +
            "W   Mostrar u ocultar la forma de onda\r\nP   Mostrar u ocultar el picómetro\r\nG   Guías de seguridad (acción 93 %, títulos 90 %) y centro\r\n" +
            "T   Transcripción · Ctrl+F   Buscar en la transcripción\r\n" +
            "Ctrl+Mayús+I   Resumen sobre el vídeo\r\nCtrl+I   Información completa\r\n" +
            "M   Añadir marcador con nota\r\nCtrl+M   Mostrar notas\r\nCtrl+Intro   Guardar nota en edición\r\nAlt+↑ / Alt+↓   (editando una nota) Nota anterior / siguiente\r\n" +
            "Ctrl+T   (editando una nota) Insertar el código de tiempo actual\r\nClic derecho en una nota   Ir, editar o eliminar\r\n" +
            "↑ / ↓   Volumen\r\nCtrl+Mayús+M   Silenciar\r\nInicio   Volver al principio\r\nS   Detener\r\nF o F11   Pantalla completa\r\nEsc   Salir de pantalla completa\r\n" +
            "Ctrl + / Ctrl −   Acercar / alejar la imagen (también con la rueda sobre el vídeo)\r\nCtrl+0   Ajustar la imagen a la ventana\r\nCtrl+1   Imagen al 100 % (píxel a píxel)\r\n" +
            "Arrastrar   Mover la imagen ampliada · Clic central: ajustar / 100 %\r\n" +
            "Clic en el código de tiempo   Escribir +200, -30 o un código para saltar; doble clic selecciona una pareja de cifras\r\n" +
            "Ctrl+G   Ir a un código de tiempo (00:00:03:10, 3:10, 310, +10)\r\nCtrl+Mayús+C   Copiar el código de tiempo\r\nCtrl+L   Mostrar lista\r\n\r\n" +
            "Mientras escribes en una nota o en el buscador, las letras son texto. Haz clic fuera del cuadro para volver a usar los atajos (la nota sigue abierta).\r\n" +
            "Doble clic sobre el vídeo: pantalla completa.\r\nEl retroceso continuo usa búsquedas precisas, sin audio, y puede ir a saltos con archivos exigentes.";
    }
}
