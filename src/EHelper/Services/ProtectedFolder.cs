using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace EHelper.Services
{
    /// <summary>
    /// Yalnız yöneticilerin yazabildiği geçici klasör. Yönetici olarak çalıştırılacak ya da okunacak dosyalar kullanıcının
    /// Temp klasöründe dursaydı, sıradan bir program onları kullanılmadan hemen önce değiştirebilirdi. Klasörün kendisi de
    /// taşınamasın diye üst klasör Windows\Temp'tir.
    /// </summary>
    internal static class ProtectedFolder
    {
        /// <summary>Yönetici yetkisi ister; yoksa hata fırlatır.</summary>
        public static string Create()
        {
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var security = new DirectorySecurity();
            // Sahip her zaman izinleri değiştirebilir; kullanıcı hesabı sahip kalmamalı.
            security.SetOwner(admins);
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            foreach (var sid in new[] { admins, system })
            {
                security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            }

            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", "EHelper_" + Guid.NewGuid().ToString("N"));
            security.CreateDirectory(path);
            return path;
        }

        public static void Delete(string path)
        {
            try { Directory.Delete(path, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
