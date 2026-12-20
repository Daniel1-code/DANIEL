using System.Windows.Input;
using DanCI.BOQ.UI.Mvvm;

namespace DanCI.BOQ.UI.ViewModels
{
    public partial class BoqWindowViewModel
    {
        private string licenseTitle = "Licence : vérification…", licenseDetail = string.Empty, licenseColor = "#FF8FA6C8", machineCode = string.Empty;
        private bool isEvaluation;
        private ICommand installLicenseCommand, copyMachineCodeCommand, activateCommand;

        /// <summary>Fenetre « Activer DanCI » : demande, cle, changement de licence.</summary>
        public ICommand ActivateCommand => activateCommand ?? (activateCommand = new RelayCommand(_ => host.RequestActivation()));

        public string LicenseTitle { get => licenseTitle; private set => Set(ref licenseTitle, value); }
        public string LicenseDetail { get => licenseDetail; private set => Set(ref licenseDetail, value); }
        public string LicenseColor { get => licenseColor; private set => Set(ref licenseColor, value); }
        public string MachineCode { get => machineCode; private set => Set(ref machineCode, value); }
        public bool IsEvaluation { get => isEvaluation; private set => Set(ref isEvaluation, value); }

        /// <summary>Etat de la licence (appele par l'hote).</summary>
        public void SetLicense(string title, string detail, string color, string code, bool evaluation)
        {
            LicenseTitle = title;
            LicenseDetail = detail;
            LicenseColor = color;
            MachineCode = code;
            IsEvaluation = evaluation;
        }

        public ICommand InstallLicenseCommand => installLicenseCommand ?? (installLicenseCommand = new RelayCommand(_ =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Fichier de licence DanCI",
                Filter = "Licence DanCI (*.danci-licence)|*.danci-licence|Tous les fichiers (*.*)|*.*"
            };
            if (dialog.ShowDialog() == true) host.RequestInstallLicense(dialog.FileName);
        }));

        public ICommand CopyMachineCodeCommand => copyMachineCodeCommand ?? (copyMachineCodeCommand = new RelayCommand(_ =>
        {
            try
            {
                System.Windows.Clipboard.SetText(MachineCode ?? string.Empty);
                Status = "Code du poste copié : " + MachineCode;
            }
            catch (System.Exception) { Status = "Code du poste : " + MachineCode; }
        }));
    }
}
