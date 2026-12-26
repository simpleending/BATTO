use std::{env, path::PathBuf, process::Command};

fn main() {
    println!("cargo:rerun-if-changed=windows");
    if env::var("CARGO_CFG_TARGET_OS").unwrap() != "windows" {
        return;
    }
    let root = PathBuf::from(env::var_os("SystemRoot").expect("Build the desktop app on Windows"));
    let dotnet = root.join(r"Microsoft.NET\Framework64\v4.0.30319");
    let speech = root.join(r"Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll");
    let output = PathBuf::from(env::var_os("OUT_DIR").unwrap()).join("Batto.Windows.exe");
    // Embed the COM interfaces in the standalone launcher. No extra DLL at runtime.
    let importer =
        PathBuf::from(env::var_os("ProgramFiles(x86)").expect("64-bit Windows required"))
            .join(r"Microsoft SDKs\Windows\v10.0A\bin\NETFX 4.8 Tools\x64\TlbImp.exe");
    let interop = output.with_file_name("Batto.NativeUI.dll");
    let imported = Command::new(importer)
        .arg(root.join(r"System32\UIAutomationCore.dll"))
        .args(["/silent", "/namespace:NativeUI"])
        .arg(format!("/out:{}", interop.display()))
        .status()
        .expect("Install the .NET Framework 4.8 SDK with TlbImp.exe to build BATTO");
    assert!(imported.success(), "Could not import Windows UI Automation");
    println!("cargo:rerun-if-env-changed=BATTO_NEEDLE_SHA256");
    let pin = env::var("BATTO_NEEDLE_SHA256").unwrap_or_default();
    assert!(pin.is_empty() || (pin.len() == 64 && pin.bytes().all(|b| b.is_ascii_hexdigit())));
    let manifest = output.with_file_name("engine.txt");
    std::fs::write(&manifest, pin).expect("Write local model manifest");
    println!("cargo:rerun-if-env-changed=BATTO_INTENT_SHA256");
    let intent_pin = env::var("BATTO_INTENT_SHA256").unwrap_or_default();
    assert!(
        intent_pin.is_empty()
            || (intent_pin.len() == 64 && intent_pin.bytes().all(|b| b.is_ascii_hexdigit()))
    );
    let intent = output.with_file_name("intent.txt");
    std::fs::write(&intent, intent_pin).expect("Write intent model manifest");
    let out = output.parent().unwrap();
    let version = out.join("Version.cs");
    // The portable Windows release uses four components, separately from the Rust crate.
    let release = include_str!("windows/RELEASE_VERSION").trim();
    let numeric = release.split('.').collect::<Vec<_>>();
    assert!(
        numeric.len() == 4
            && numeric.iter().all(|part| {
                !part.is_empty()
                    && part.bytes().all(|b| b.is_ascii_digit())
                    && part.parse::<u16>().map_or(false, |v| v < u16::MAX)
            }),
        "Expected a four-part numeric Windows release"
    );
    std::fs::write(
        &version,
        format!(
            "using System.Reflection;\n[assembly: AssemblyVersion(\"{release}\")]\n\
             [assembly: AssemblyInformationalVersion(\"{release}\")]\n[assembly: AssemblyProduct(\"BATTO\")]"
        ),
    )
    .expect("Write Windows version metadata");
    if env::var("CARGO_CFG_TARGET_ENV").as_deref() == Ok("msvc") {
        let sdk =
            PathBuf::from(env::var_os("ProgramFiles(x86)").unwrap()).join(r"Windows Kits\10\bin");
        let rc = std::fs::read_dir(sdk)
            .expect("Install the Windows SDK")
            .filter_map(Result::ok)
            .map(|entry| entry.path().join(r"x64\rc.exe"))
            .filter(|path| path.is_file())
            .max()
            .expect("Install the Windows SDK x64 resource compiler");
        let icon = out.join("launcher.res");
        let compiled = Command::new(rc)
            .args(["/nologo", "/fo"])
            .arg(&icon)
            .arg("windows/launcher.rc")
            .status()
            .expect("Run rc.exe");
        assert!(compiled.success(), "Could not compile the BATTO icon");
        println!("cargo:rustc-link-arg-bin=batto={}", icon.display());
    }
    let baked = Command::new(root.join(r"System32\WindowsPowerShell\v1.0\powershell.exe"))
        .args([
            "-NoProfile",
            "-NonInteractive",
            "-File",
            "windows/bake.ps1",
            "-Out",
        ])
        .arg(out)
        .status()
        .expect("Run the Windows asset build");
    assert!(baked.success(), "Could not generate glass resources");
    let status = Command::new(dotnet.join("csc.exe"))
        .args(["Panel", "Dialog", "Pill", "Note"].iter().flat_map(|surface| {
            ["Day", "Night"].map(|theme| {
                let name = format!("{surface}{theme}");
                let file = out.join(format!("{name}.deflate"));
                format!("/resource:{},{name}", file.display())
            })
        }))
        .arg(format!("/resource:{},EnginePin", manifest.display()))
        .arg(format!("/resource:{},IntentPin", intent.display()))
        .arg(format!("/link:{}", interop.display()))
        .args(["/nologo", "/target:winexe", "/platform:x64", "/optimize+", "/warnaserror+", "/codepage:65001"])
        .arg(format!("/lib:{}", dotnet.join("WPF").display()))
        .arg(format!("/reference:{}", speech.display()))
        .arg("/reference:System.Runtime.WindowsRuntime.dll")
        .arg("/reference:System.Web.Extensions.dll,System.IO.Compression.dll")
        .arg(format!("/reference:{}",root.join(r"Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Runtime.dll").display()))
        .arg(format!("/reference:{}", std::fs::read_dir(PathBuf::from(env::var_os("ProgramFiles(x86)").unwrap()).join(r"Windows Kits\10\UnionMetadata")).expect("Windows SDK metadata")
            .flatten().filter(|e| e.file_name().to_string_lossy().starts_with("10.")).map(|e| e.path().join("Windows.winmd")).filter(|p|p.is_file()).max().expect("Windows 10 SDK metadata").display()))
        .arg("/reference:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,System.Security.dll,System.Windows.Forms.dll,System.Drawing.dll,Accessibility.dll")
        .arg("/resource:windows/Launcher.xaml,Launcher")
        .arg("/resource:windows/Overlay.xaml,Overlay")
        .arg("/resource:windows/thumb.png,Thumb")
        .arg("/resource:windows/navigation.txt,Navigation")
        .arg("/resource:windows/tlds.txt,PublicRoots")
        .arg(format!("/resource:{},Commands",out.join("commands.txt").display()))
        .arg(format!("/resource:{},Guided",out.join("guided.txt").display()))
        .arg("/win32icon:windows/batto.ico")
        .arg("/resource:windows/batto.ico,BattoIcon")
        .args(["github.com", "www.reddit.com", "www.wikipedia.org", "www.youtube.com"].map(|host| format!("/resource:windows/icons/{host}.ico,{host}")))
        .arg(format!("/out:{}", output.display()))
        .arg(version)
        .arg(r"windows\*.cs")
        .status()
        .expect("Windows requires the inbox .NET Framework 4.8 compiler");
    assert!(status.success(), "Could not compile the Windows launcher");
    println!("cargo:rustc-env=BATTO_DESKTOP={}", output.display());
}
