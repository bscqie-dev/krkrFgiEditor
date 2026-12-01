using System.Drawing;
using System.Windows.Forms;

namespace krkrFgiEditor
{
    public partial class PictureWin : Form
    {
        public PictureWin(Image image)
        {
            InitializeComponent();
            SingleImage.Show(fgiBox, image);
            Disposed += (s, e) => fgiBox.Image?.Dispose();
        }
    }
}
