using System.Windows.Input;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    public partial class BoqWindowViewModel
    {
        private ICommand analyzeIfcCommand;

        /// <summary>Metre d'un fichier IFC (ArchiCAD, Tekla, Allplan...) avec les prix du projet ouvert.</summary>
        public ICommand AnalyzeIfcCommand => analyzeIfcCommand ?? (analyzeIfcCommand = new RelayCommand(_ =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Maquette IFC à métrer (ArchiCAD, Tekla, Allplan, Revit…)",
                Filter = "Fichier IFC (*.ifc)|*.ifc"
            };
            if (dialog.ShowDialog() != true) return;
            IsBusy = true;
            Status = "Lecture du fichier IFC et calcul du BOQ…";
            host.RequestAnalyzeIfc(dialog.FileName);
        }, _ => !IsBusy));
    }
}
