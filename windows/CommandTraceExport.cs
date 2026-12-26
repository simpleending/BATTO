using System;
using System.IO;
using System.Text;

namespace Batto {
    // The UI calls this only on an explicit Export click. No default/export
    // startup write, no overwrite, no fallback to a different drive or network.
    static class CommandTraceExport {
        internal static string Save(CommandTrace trace){
            if(trace==null || !trace.HasEvidence)throw new InvalidOperationException();
            const string root=@"D:\";
            const string folder=@"D:\BATTO-Command-Traces";
            var drive=new DriveInfo(root);
            if(!drive.IsReady || (drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable) ||
                (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            Directory.CreateDirectory(folder);
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException();
            // Unique filename only; no date/account/device identifiers in the receipt.
            string file=Path.Combine(folder,"batto-command-trace-"+Guid.NewGuid().ToString("N")+".txt");
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(output,new UTF8Encoding(false)))writer.Write(trace.Snapshot());
            return file;
        }
    }
}