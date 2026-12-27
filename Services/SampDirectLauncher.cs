using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SampLauncher.Services;

/// <summary>
/// Launches GTA:SA directly with samp.dll injected before the main thread resumes,
/// bypassing samp.exe so SampLauncher acts as a standalone SA-MP launcher.
/// </summary>
public static class SampDirectLauncher
{
    private const uint CREATE_SUSPENDED = 0x00000004;
    private const uint HIGH_PRIORITY_CLASS = 0x00000080;
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;
    private const uint PAGE_EXECUTE_READ = 0x20;
    private const uint WAIT_OBJECT_0 = 0x00000000;

    // Position-independent 32-bit x86 stdcall stub (compiled & verified from samp_stub.cpp via g++ -m32 -Os):
    // Walks PEB32->Ldr->InMemoryOrderModuleList, resolves non-forwarded kernel32!LoadLibraryW,
    // and tail-calls LoadLibraryW(sampPath), returning the loaded HMODULE as thread exit code.
    private static readonly byte[] LoadLibraryWStub32 =
    [
        0x55, 0x89, 0xE5, 0x57, 0x56, 0x53, 0x83, 0xEC, 0x1C, 0x8B, 0x45, 0x08, 0x89, 0x45, 0xD8, 0x64,
        0xA1, 0x30, 0x00, 0x00, 0x00, 0x8B, 0x40, 0x0C, 0x8D, 0x48, 0x14, 0x89, 0x4D, 0xE0, 0x8B, 0x48,
        0x14, 0x3B, 0x4D, 0xE0, 0x0F, 0x84, 0x0D, 0x01, 0x00, 0x00, 0x8B, 0x41, 0x10, 0x85, 0xC0, 0x0F,
        0x84, 0xFB, 0x00, 0x00, 0x00, 0x66, 0x81, 0x38, 0x4D, 0x5A, 0x0F, 0x85, 0xF0, 0x00, 0x00, 0x00,
        0x8B, 0x50, 0x3C, 0x01, 0xC2, 0x81, 0x3A, 0x50, 0x45, 0x00, 0x00, 0x0F, 0x85, 0xDF, 0x00, 0x00,
        0x00, 0x66, 0x81, 0x7A, 0x18, 0x0B, 0x01, 0x0F, 0x85, 0xD3, 0x00, 0x00, 0x00, 0x8B, 0x72, 0x7C,
        0x8B, 0x5A, 0x78, 0x89, 0x75, 0xEC, 0x85, 0xDB, 0x0F, 0x84, 0xC2, 0x00, 0x00, 0x00, 0x85, 0xF6,
        0x0F, 0x84, 0xBA, 0x00, 0x00, 0x00, 0x8D, 0x14, 0x18, 0x8B, 0x72, 0x18, 0x8B, 0x7A, 0x1C, 0x89,
        0x75, 0xDC, 0x8B, 0x72, 0x20, 0x89, 0x7D, 0xE4, 0x8B, 0x7A, 0x24, 0x31, 0xD2, 0x01, 0xC6, 0x89,
        0x55, 0xF0, 0x89, 0x75, 0xE8, 0x01, 0xC7, 0x8B, 0x55, 0xDC, 0x39, 0x55, 0xF0, 0x0F, 0x84, 0x8D,
        0x00, 0x00, 0x00, 0x8B, 0x75, 0xE8, 0x89, 0xC2, 0x03, 0x16, 0x80, 0x3A, 0x4C, 0x75, 0x72, 0x80,
        0x7A, 0x01, 0x6F, 0x75, 0x6C, 0x80, 0x7A, 0x02, 0x61, 0x75, 0x66, 0x80, 0x7A, 0x03, 0x64, 0x75,
        0x60, 0x80, 0x7A, 0x04, 0x4C, 0x75, 0x5A, 0x80, 0x7A, 0x05, 0x69, 0x75, 0x54, 0x80, 0x7A, 0x06,
        0x62, 0x75, 0x4E, 0x80, 0x7A, 0x07, 0x72, 0x75, 0x48, 0x80, 0x7A, 0x08, 0x61, 0x75, 0x42, 0x80,
        0x7A, 0x09, 0x72, 0x75, 0x3C, 0x80, 0x7A, 0x0A, 0x79, 0x75, 0x36, 0x80, 0x7A, 0x0B, 0x57, 0x75,
        0x30, 0x80, 0x7A, 0x0C, 0x00, 0x75, 0x2A, 0x0F, 0xB7, 0x17, 0x8B, 0x75, 0xE4, 0x8D, 0x14, 0x90,
        0x8B, 0x14, 0x32, 0x39, 0xDA, 0x73, 0x11, 0x01, 0xC2, 0x8B, 0x45, 0xD8, 0x89, 0x45, 0x08, 0x83,
        0xC4, 0x1C, 0x5B, 0x5E, 0x5F, 0x5D, 0xFF, 0xE2, 0x8B, 0x75, 0xEC, 0x01, 0xDE, 0x39, 0xF2, 0x73,
        0xE6, 0xFF, 0x45, 0xF0, 0x83, 0xC7, 0x02, 0x83, 0x45, 0xE8, 0x04, 0xE9, 0x67, 0xFF, 0xFF, 0xFF,
        0x8B, 0x09, 0xE9, 0xEA, 0xFE, 0xFF, 0xFF, 0x83, 0xC4, 0x1C, 0x31, 0xC0, 0x5B, 0x5E, 0x5F, 0x5D,
        0xC2, 0x04, 0x00, 0x90
    ];

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(
        string? lpApplicationName,
        StringBuilder lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        bool bInheritHandles,
        uint dwCreationFlags,
        IntPtr lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFOW lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtectEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint flNewProtect, out uint lpflOldProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, nuint dwStackSize, IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, out uint lpThreadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(IntPtr hThread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(string lpModuleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    public static void KillExistingInstances()
    {
        foreach (string name in new[] { "gta_sa", "samp" })
        {
            foreach (var proc in Process.GetProcessesByName(name))
            {
                try { proc.Kill(); proc.WaitForExit(1500); } catch { }
            }
        }
    }

    public static (bool ok, int processId, string message) Launch(
        string gameDir,
        string nickname,
        string host,
        int port,
        bool prioritizeHigh,
        string? password = null)
    {
        string gtaExe = Path.Combine(gameDir, "gta_sa.exe");
        if (!File.Exists(gtaExe))
            return (false, 0, $"Не найден файл gta_sa.exe по пути: {gameDir}");

        string sampDll = Path.Combine(gameDir, "samp.dll");
        if (!File.Exists(sampDll))
            return (false, 0, $"Не найден файл samp.dll по пути: {gameDir}. Для самостоятельного подключения без samp.exe необходим samp.dll.");

        KillExistingInstances();

        string cleanNick = string.IsNullOrWhiteSpace(nickname) ? "Player" : nickname.Replace("\"", "").Trim();
        string cleanHost = host.Trim();
        var cmd = new StringBuilder($"\"{gtaExe}\" -c -n {cleanNick} -h {cleanHost} -p {port}");
        if (!string.IsNullOrEmpty(password))
            cmd.Append($" -z {password.Replace("\"", "").Trim()}");

        var si = new STARTUPINFOW { cb = Marshal.SizeOf<STARTUPINFOW>() };
        if (!CreateProcessW(gtaExe, cmd, IntPtr.Zero, IntPtr.Zero, false, CREATE_SUSPENDED, IntPtr.Zero, gameDir, ref si, out var pi))
        {
            int err = Marshal.GetLastWin32Error();
            return (false, 0, $"Не удалось запустить gta_sa.exe (Win32 {err}: {new Win32Exception(err).Message}).");
        }

        IntPtr remoteMem = IntPtr.Zero;
        IntPtr remoteThread = IntPtr.Zero;
        try
        {
            byte[] dllPathBytes = Encoding.Unicode.GetBytes(sampDll + "\0");
            const int pathOffset = 512;
            nuint allocSize = Environment.Is64BitProcess ? (nuint)(pathOffset + dllPathBytes.Length) : (nuint)dllPathBytes.Length;

            remoteMem = VirtualAllocEx(pi.hProcess, IntPtr.Zero, allocSize, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
            if (remoteMem == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "VirtualAllocEx failed");

            IntPtr startAddr;
            IntPtr paramAddr;

            if (Environment.Is64BitProcess)
            {
                if (!WriteProcessMemory(pi.hProcess, remoteMem, LoadLibraryWStub32, (nuint)LoadLibraryWStub32.Length, out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "WriteProcessMemory(stub) failed");

                if (!VirtualProtectEx(pi.hProcess, remoteMem, (nuint)LoadLibraryWStub32.Length, PAGE_EXECUTE_READ, out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "VirtualProtectEx(RX) failed");

                paramAddr = IntPtr.Add(remoteMem, pathOffset);
                if (!WriteProcessMemory(pi.hProcess, paramAddr, dllPathBytes, (nuint)dllPathBytes.Length, out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "WriteProcessMemory(path) failed");

                startAddr = remoteMem;
            }
            else
            {
                IntPtr k32 = GetModuleHandleW("kernel32.dll");
                startAddr = GetProcAddress(k32, "LoadLibraryW");
                if (startAddr == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "GetProcAddress(LoadLibraryW) failed");

                paramAddr = remoteMem;
                if (!WriteProcessMemory(pi.hProcess, paramAddr, dllPathBytes, (nuint)dllPathBytes.Length, out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "WriteProcessMemory(path) failed");
            }

            remoteThread = CreateRemoteThread(pi.hProcess, IntPtr.Zero, 0, startAddr, paramAddr, 0, out _);
            if (remoteThread == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateRemoteThread(samp.dll) failed");

            uint wait = WaitForSingleObject(remoteThread, 15000);
            if (wait != WAIT_OBJECT_0)
                throw new TimeoutException("Тайм-аут загрузки samp.dll в процесс gta_sa.exe.");

            if (!GetExitCodeThread(remoteThread, out uint remoteModuleBase) || remoteModuleBase == 0)
                throw new InvalidOperationException("samp.dll вернул NULL при LoadLibraryW (возможна несовместимость или отсутствие зависимостей в папке игры).");

            VirtualFreeEx(pi.hProcess, remoteMem, 0, MEM_RELEASE);
            remoteMem = IntPtr.Zero;

            if (prioritizeHigh)
                SetPriorityClass(pi.hProcess, HIGH_PRIORITY_CLASS);

            if (ResumeThread(pi.hThread) == uint.MaxValue)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "ResumeThread failed");

            return (true, (int)pi.dwProcessId, $"Прямой запуск SA-MP ({cleanHost}:{port}) под ником {cleanNick}...");
        }
        catch (Exception ex)
        {
            if (remoteMem != IntPtr.Zero)
            {
                try { VirtualFreeEx(pi.hProcess, remoteMem, 0, MEM_RELEASE); } catch { }
            }
            try { TerminateProcess(pi.hProcess, 1); } catch { }
            return (false, 0, $"Ошибка запуска gta_sa.exe с samp.dll: {ex.Message}");
        }
        finally
        {
            if (remoteThread != IntPtr.Zero) CloseHandle(remoteThread);
            if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
            if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
        }
    }
}

