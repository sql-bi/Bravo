using System.Drawing;
using System.Windows.Forms;

namespace Bravo.Shell;

/// <summary>
/// Shows Bravo's logo while the page isn't there: until it has loaded, and after the browser has failed.
/// </summary>
internal sealed class SplashScreen : PictureBox
{
    // The page's own background colors, so that the window doesn't change color when the page appears.
    private static readonly Color s_darkBackColor = Color.FromArgb(0x20, 0x20, 0x20);
    private static readonly Color s_lightBackColor = Color.FromArgb(0xF3, 0xF3, 0xF3);

    public SplashScreen()
    {
        BackColor = Application.SystemColorMode == SystemColorMode.Dark ? s_darkBackColor : s_lightBackColor;
        Image = new Bitmap(typeof(Program), "Assets.bravo.png");
        SizeMode = PictureBoxSizeMode.CenterImage;
    }
}
