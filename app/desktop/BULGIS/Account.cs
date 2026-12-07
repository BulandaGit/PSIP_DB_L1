using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace PsipGis
{
    internal sealed class LocalAccount
    {
        public const int MinimumPasswordLength = 8;
        private const int Iterations = 600000;
        private readonly string path;

        public LocalAccount(string path) { this.path = path; }
        public bool Exists { get { return File.Exists(path); } }

        public void Create(string name, string password)
        {
            if (name.Trim().Length == 0 || name.Length > 60 || name.IndexOfAny(new[] { '\n', '\r' }) >= 0 ||
                password.Length < MinimumPasswordLength || password.Length > 256)
                throw new ArgumentException("Podaj login oraz hasło o długości od " + MinimumPasswordLength + " do 256 znaków.");
            var salt = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(salt);
            var keys = new[] { name.Trim(), Convert.ToBase64String(salt), Convert.ToBase64String(Derive(password, salt)) };
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                File.WriteAllLines(temporary, keys);
                File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public bool Verify(string name, string password)
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length != 3) throw new InvalidDataException("Zapis konta lokalnego jest nieczytelny.");
            var salt = Convert.FromBase64String(lines[1]);
            var expected = Convert.FromBase64String(lines[2]);
            if (salt.Length != 32 || expected.Length != 32) throw new InvalidDataException("Zapis konta lokalnego jest nieczytelny.");
            var proposed = Derive(password, salt);
            int differences = 0;
            for (int index = 0; index < expected.Length; index++) differences |= proposed[index] ^ expected[index];
            return differences == 0 && String.Equals(name.Trim(), lines[0], StringComparison.OrdinalIgnoreCase);
        }

        private static byte[] Derive(string password, byte[] salt)
        {
            using (var kdf = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256))
                return kdf.GetBytes(32);
        }
    }

    internal sealed class AccountDialog : Form
    {
        public AccountDialog(LocalAccount account, bool dark)
        {
            bool setup = !account.Exists;
            Theme.FixedDialog(this, (setup ? "Utwórz konto lokalne " : "Zaloguj do ") + Program.DisplayName,
                420, setup ? 267 : 214);
            var name = new TextBox { MaxLength = 60, AccessibleName = "Login" };
            var password = new TextBox { MaxLength = 256, UseSystemPasswordChar = true, AccessibleName = "Hasło" };
            var confirm = new TextBox { MaxLength = 256, UseSystemPasswordChar = true, AccessibleName = "Powtórz hasło" };
            var error = Theme.Label("", 10, false);
            error.ForeColor = Color.Maroon;
            Theme.Place(this, Theme.Label(setup ? "Hasło do konta lokalnego ma co najmniej " + LocalAccount.MinimumPasswordLength + " znaków." :
                "Wprowadź dane konta lokalnego.", 11, false), 14, 10, 390, 30);
            Theme.Place(this, Theme.Label("Login", 11, false), 14, 45, 390, 20);
            Theme.Place(this, name, 14, 66, 390, 25);
            Theme.Place(this, Theme.Label("Hasło", 11, false), 14, 95, 390, 20);
            Theme.Place(this, password, 14, 116, 390, 25);
            if (setup)
            {
                Theme.Place(this, Theme.Label("Powtórz hasło", 11, false), 14, 145, 390, 20);
                Theme.Place(this, confirm, 14, 166, 390, 25);
            }
            Theme.Place(this, error, 14, setup ? 193 : 145, 390, 30);
            int buttonY = ClientSize.Height - 37;
            Theme.AddSubmit(this, setup ? "Utwórz konto" : "Zaloguj", 277, buttonY, 127, 29, (sender, args) =>
            {
                try
                {
                    if (setup)
                    {
                        if (password.Text != confirm.Text) { error.Text = "Hasła się różnią."; return; }
                        account.Create(name.Text, password.Text);
                    }
                    else if (!account.Verify(name.Text, password.Text))
                    {
                        error.Text = "Nieprawidłowy login lub hasło.";
                        return;
                    }
                    DialogResult = DialogResult.OK;
                }
                catch (Exception failure) { error.Text = failure.Message; }
            });
            Theme.AddCancel(this, 184, buttonY, 87, 29);
            Theme.Apply(this, dark);
        }
    }
}
