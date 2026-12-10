using System.Windows.Forms;

namespace Screens
{
    public class VideoClipper
    {
        public static void Clip()
        {
            if (VideoRecorderForm.FindFfmpeg() == null)
            {
                MessageBox.Show(
                    "Не найден ffmpeg.exe.\n\n" +
                    "Положите ffmpeg.exe рядом с Screens.exe или добавьте его в PATH, " +
                    "после чего попробуйте снова.",
                    "Screens — видео",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Clipper.Terminate();
                return;
            }

            Clipper.SelectArea(rect => new VideoRecorderForm(rect).Run());
        }
    }
}
