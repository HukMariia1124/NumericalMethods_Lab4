using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Lab4.Models
{
    public class PointEntry : INotifyPropertyChanged
    {
        private string _x = "";
        private string _y = "";

        public string X
        {
            get => _x;
            set { _x = value; OnPropertyChanged(); }
        }

        public string Y
        {
            get => _y;
            set { _y = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
