// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Prisma
{
    // Transcripción en este equipo con whisper.cpp (MIT) y el modelo «small» de Whisper (MIT).
    // Nada del vídeo sale del ordenador. La primera vez, y solo si el usuario lo acepta, se
    // descargan el programa y el modelo (unos 490 MB) de sus webs oficiales, y cada archivo se
    // comprueba con su huella SHA-256 antes de usarlo, igual que el motor de vídeo.
    internal static class Transcriber
    {
        private const string EngineUrl = "https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.0/whisper-bin-x64.zip";
        private const string EngineZipHash = "00C4304B6BE363A224A4B69829DF49009F74131DF8C3CE6A5878B89A11CD26EF";
        private const string ModelUrl = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin";
        private const string ModelHash = "1BE3A9B2063867B937E64E2EC7483364A79917E157FA98C5D94B5C1FFFEA987B";
        private const string ModelName = "ggml-small.bin", ModelChecked = "ggml-small.verificado";
        private static readonly Dictionary<string, string> EngineFiles = new Dictionary<string, string>
        {
            { "whisper-cli.exe", "288728A5ECFE29BE2E5B282C349532DABCD3B02583015784A678C7063E6BD738" },
            { "whisper.dll", "FA1BFDAB64E9454AD6DC547AA2946C7B63CEA417DD65A97A8469DFACA9C88086" },
            { "ggml.dll", "7DE79C40ABC766DF18129DB8BF35AC4FFCEAC622C4EC0282DAC04754892B984D" },
            { "ggml-base.dll", "4DFB48897756DF6567BDDA8C8CE937F59A02399F2F8DA46295472E660C55E90D" },
            { "ggml-cpu.dll", "C79EF7EE3CD5C10A2FCAC497E48C75ABC407575D83A8B784D273154E4F012559" },
        };
        // Windows no encuentra una DLL del sistema (STATUS_DLL_NOT_FOUND): falta el Visual C++ de Microsoft.
        private const int MissingDll = unchecked((int)0xC0000135);

        public static bool IsInstalled(string folder)
        {
            try
            {
                string model = Path.Combine(folder, ModelName), check = Path.Combine(folder, ModelChecked);
                if (!File.Exists(model) || !File.Exists(check) || File.ReadAllText(check).Trim() != new FileInfo(model).Length.ToString(CultureInfo.InvariantCulture)) return false;
                return EngineFiles.All(f => File.Exists(Path.Combine(folder, f.Key)) && Hash(Path.Combine(folder, f.Key)) == f.Value);
            }
            catch { return false; }
        }

        // Descarga y comprueba lo que falte. Devuelve "" si todo está listo, o el motivo del fallo.
        public static string Install(string folder, Func<bool> cancelled, Action<string, double> progress)
        {
            Directory.CreateDirectory(folder);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            try
            {
                if (!EngineFiles.All(f => File.Exists(Path.Combine(folder, f.Key)) && Hash(Path.Combine(folder, f.Key)) == f.Value))
                {
                    string zip = Path.Combine(folder, "whisper.zip.part");
                    Download(EngineUrl, zip, cancelled, p => progress("Descargando el programa de transcripción", p));
                    if (Hash(zip) != EngineZipHash) { File.Delete(zip); return "el programa descargado no coincide con su huella publicada"; }
                    using (ZipArchive archive = new ZipArchive(File.OpenRead(zip), ZipArchiveMode.Read))
                        foreach (ZipArchiveEntry entry in archive.Entries)
                        {
                            if (!EngineFiles.ContainsKey(entry.Name)) continue;
                            string target = Path.Combine(folder, entry.Name);
                            using (Stream source = entry.Open()) using (FileStream output = File.Create(target)) source.CopyTo(output);
                            if (Hash(target) != EngineFiles[entry.Name]) { File.Delete(target); return "un archivo del programa no coincide con su huella"; }
                        }
                    File.Delete(zip);
                }
                string model = Path.Combine(folder, ModelName), check = Path.Combine(folder, ModelChecked);
                if (!IsInstalled(folder))
                {
                    string part = model + ".part";
                    Download(ModelUrl, part, cancelled, p => progress("Descargando el modelo de voz (unos 490 MB)", p));
                    progress("Comprobando el modelo de voz", 1);
                    if (Hash(part) != ModelHash) { File.Delete(part); return "el modelo descargado no coincide con su huella publicada"; }
                    if (File.Exists(model)) File.Delete(model);
                    File.Move(part, model);
                    File.WriteAllText(check, new FileInfo(model).Length.ToString(CultureInfo.InvariantCulture));
                }
                return IsInstalled(folder) ? "" : "la instalación no se ha completado";
            }
            catch (OperationCanceledException) { return "cancelado"; }
            catch (Exception ex) { return ex.Message; }
        }

        private static void Download(string url, string path, Func<bool> cancelled, Action<double> progress)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "Prisma"; request.AllowAutoRedirect = true; request.Timeout = 30000; request.ReadWriteTimeout = 60000;
            using (WebResponse response = request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = File.Create(path))
            {
                long total = response.ContentLength, done = 0;
                byte[] buffer = new byte[1 << 16];
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    output.Write(buffer, 0, read); done += read;
                    if (total > 0) progress((double)done / total);
                }
            }
        }

        private static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create()) using (FileStream f = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "");
        }

        // Transcribe un WAV de 16 kHz en mono. Devuelve null si falla y deja el motivo en error.
        public static Transcript Run(string folder, string wav, Func<bool> cancelled, Action<double> progress, out string error)
        {
            error = "";
            string output = Path.Combine(Path.GetTempPath(), "prisma-transcripcion-" + Guid.NewGuid().ToString("N"));
            ProcessStartInfo start = new ProcessStartInfo(Path.Combine(folder, "whisper-cli.exe"))
            {
                Arguments = "-m \"" + Path.Combine(folder, ModelName) + "\" -f \"" + wav + "\" -l auto -oj -pp -of \"" + output + "\" -t " + Math.Max(1, Math.Min(8, Environment.ProcessorCount)).ToString(CultureInfo.InvariantCulture),
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = folder, StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8
            };
            Regex percent = new Regex(@"progress\s*=\s*(\d+)%");
            try
            {
                using (Process process = Process.Start(start))
                {
                    DataReceivedEventHandler read = delegate(object sender, DataReceivedEventArgs e)
                    {
                        Match m = e.Data == null ? Match.Empty : percent.Match(e.Data);
                        if (m.Success) progress(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / 100.0);
                    };
                    process.ErrorDataReceived += read; process.OutputDataReceived += read;
                    process.BeginErrorReadLine(); process.BeginOutputReadLine();
                    while (!process.WaitForExit(200))
                        if (cancelled()) { try { process.Kill(); } catch { } error = "cancelado"; return null; }
                    process.WaitForExit();
                    if (process.ExitCode == MissingDll) { error = "falta el «Microsoft Visual C++ Redistributable» (x64). Instálalo desde la web de Microsoft (aka.ms/vs/17/release/vc_redist.x64.exe) y vuelve a transcribir"; return null; }
                    if (process.ExitCode != 0 || !File.Exists(output + ".json")) { error = "el programa de transcripción terminó con el código " + process.ExitCode; return null; }
                }
                return Parse(File.ReadAllText(output + ".json", Encoding.UTF8));
            }
            catch (Exception ex) { error = ex.Message; return null; }
            finally { try { if (File.Exists(output + ".json")) File.Delete(output + ".json"); } catch { } }
        }

        // El JSON de whisper.cpp: transcription[] con offsets.from / offsets.to (ms) y text.
        internal static Transcript Parse(string json)
        {
            Dictionary<string, object> root = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.DeserializeObject(json) as Dictionary<string, object>;
            Transcript transcript = new Transcript { Engine = "whisper.cpp 1.9.0 · ggml-small" };
            object value;
            if (root == null) return transcript;
            if (root.TryGetValue("result", out value) && value is Dictionary<string, object> && ((Dictionary<string, object>)value).TryGetValue("language", out value)) transcript.Language = value as string ?? "";
            if (!root.TryGetValue("transcription", out value) || !(value is object[])) return transcript;
            foreach (object item in (object[])value)
            {
                Dictionary<string, object> segment = item as Dictionary<string, object>;
                object offsets, text;
                if (segment == null || !segment.TryGetValue("offsets", out offsets) || !segment.TryGetValue("text", out text)) continue;
                Dictionary<string, object> o = offsets as Dictionary<string, object>;
                if (o == null || !o.ContainsKey("from") || !o.ContainsKey("to")) continue;
                string clean = (text as string ?? "").Trim();
                if (clean.Length == 0) continue;
                transcript.Segments.Add(new TranscriptSegment { Start = Convert.ToDouble(o["from"], CultureInfo.InvariantCulture) / 1000, End = Convert.ToDouble(o["to"], CultureInfo.InvariantCulture) / 1000, Text = clean });
            }
            return transcript;
        }
    }
}
