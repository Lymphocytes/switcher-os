// Switcher OS installer for Windows PE (the small Windows that an install USB stick starts).
// Windows Setup starts this program before it shows any page of its own (autounattend.xml, windowsPE pass).
// It asks two things with the controller or keyboard (which Windows edition, which disk), then installs Windows
// from the stick's own sources\install.wim with DISM, makes it startable with bcdboot, copies Switcher OS on, and restarts.
// Exit code 0 = "use Windows' own setup instead": Setup then carries on with its normal pages.
//
// Plain C and Win32 only: Windows PE has no .NET. Built with mingw-w64 (see build.sh).
//   SwitcherPE.exe            run for real (only inside Windows PE: it refuses to touch disks anywhere else)
//   SwitcherPE.exe --demo     made-up disks and a pretend install, for trying the pages on any PC
//   SwitcherPE.exe --shot DIR writes every page as a picture into DIR and exits
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <winioctl.h>
#include <setupapi.h>
#include <shellapi.h>
#include <stdio.h>
#include <stdlib.h>
#include <wchar.h>

#define MAXI 24
typedef struct { wchar_t name[160], sub[200]; int id; unsigned long long bytes; int removable; } Row;

enum { P_WELCOME, P_EDITION, P_DISK, P_CONFIRM, P_WORK, P_DONE, P_ERROR, P_COUNT };
static int page = P_WELCOME, sel = 0, demo = 0, inPE = 0, uefi = 1;
static Row editions[MAXI], disks[MAXI];
static int nEd = 0, nDisk = 0, edPick = 0, diskPick = 0;
static wchar_t root[MAX_PATH], image[MAX_PATH], swm[MAX_PATH], errText[600];
static volatile int percent = 0, step = 0, hold = 0, countdown = 15, working = 0;
static const wchar_t *steps[] = { L"Getting the disk ready", L"Copying Windows", L"Making it start", L"Adding Switcher OS", L"Finishing" };
static HWND win; static HFONT fBig, fHead, fText, fSmall, fBold; static int W, H; static double S;
static FILE *logf; static int padKind = 0; /* 0 keyboard, 1 Xbox letters, 2 PlayStation shapes, 3 Nintendo letters */
static wchar_t letW = L'W', letS = L'S';

static void Log(const wchar_t *fmt, ...) {
    if (!logf) return; va_list a; va_start(a, fmt); SYSTEMTIME t; GetLocalTime(&t);
    fwprintf(logf, L"%02d:%02d:%02d ", t.wHour, t.wMinute, t.wSecond); vfwprintf(logf, fmt, a); fwprintf(logf, L"\n"); fflush(logf); va_end(a);
}

// ---------------------------------------------------------------- running Windows' own tools

typedef void (*LineFn)(const char *line);
static void LogTool(const char *line) { // what Windows' tools say. As wide text: the log is UTF-8, and plain text written to it is lost
    wchar_t w[600]; if (!logf || strchr(line, '%')) return; if (MultiByteToWideChar(CP_OEMCP, 0, line, -1, w, 600)) fwprintf(logf, L"  %ls\n", w);
}
static int Run(const wchar_t *cmd, LineFn each) {
    SECURITY_ATTRIBUTES sa = { sizeof sa, NULL, TRUE }; HANDLE r, w;
    if (!CreatePipe(&r, &w, &sa, 0)) return -1;
    SetHandleInformation(r, HANDLE_FLAG_INHERIT, 0);
    STARTUPINFOW si = { sizeof si }; si.dwFlags = STARTF_USESTDHANDLES | STARTF_USESHOWWINDOW; si.hStdOutput = w; si.hStdError = w; si.wShowWindow = SW_HIDE;
    PROCESS_INFORMATION pi; wchar_t buf[1200]; wcsncpy(buf, cmd, 1199); buf[1199] = 0;
    Log(L"run: %ls", cmd);
    if (!CreateProcessW(NULL, buf, NULL, NULL, TRUE, CREATE_NO_WINDOW, NULL, NULL, &si, &pi)) { CloseHandle(r); CloseHandle(w); Log(L"  could not start (%lu)", GetLastError()); return -1; }
    CloseHandle(w);
    char line[600]; int n = 0; char c; DWORD got;
    while (ReadFile(r, &c, 1, &got, NULL) && got == 1) {
        if (c == '\r' || c == '\n') { if (n) { line[n] = 0; if (each) each(line); LogTool(line); n = 0; } }
        else if (n < 598) line[n++] = c;
    }
    if (n) { line[n] = 0; if (each) each(line); LogTool(line); }
    WaitForSingleObject(pi.hProcess, INFINITE); DWORD code = 1; GetExitCodeProcess(pi.hProcess, &code);
    CloseHandle(pi.hProcess); CloseHandle(pi.hThread); CloseHandle(r); Log(L"  exit %lu", code);
    return (int)code;
}

static void OnDismProgress(const char *l) { const char *p = strchr(l, '%'); if (!p) return; while (p > l && (p[-1] == '.' || (p[-1] >= '0' && p[-1] <= '9'))) p--; percent = atoi(p); InvalidateRect(win, NULL, FALSE); }

static int curIndex = 0;
static void OnImageInfo(const char *l) {
    if (!strncmp(l, "Index : ", 8)) { curIndex = atoi(l + 8); }
    else if (!strncmp(l, "Name : ", 7) && curIndex && nEd < MAXI) { editions[nEd].id = curIndex; MultiByteToWideChar(CP_OEMCP, 0, l + 7, -1, editions[nEd].name, 159); nEd++; curIndex = 0; }
}

// ---------------------------------------------------------------- what's in this PC

static int Exists(const wchar_t *p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; }

static void FindImage(void) {
    const wchar_t *names[] = { L"install.wim", L"install.esd", L"install.swm" };
    for (int i = 0; i < 3; i++) { swprintf(image, MAX_PATH, L"%ls\\sources\\%ls", root, names[i]); if (Exists(image)) { if (i == 2) swprintf(swm, MAX_PATH, L"%ls\\sources\\install*.swm", root); return; } }
    image[0] = 0;
}

static int DiskOfVolume(wchar_t letter) {
    wchar_t p[16]; swprintf(p, 16, L"\\\\.\\%lc:", letter);
    HANDLE h = CreateFileW(p, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL); if (h == INVALID_HANDLE_VALUE) return -1;
    struct { DWORD n; DISK_EXTENT e[4]; } ext; DWORD got; int d = -1;
    if (DeviceIoControl(h, IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS, NULL, 0, &ext, sizeof ext, &got, NULL) && ext.n) d = (int)ext.e[0].DiskNumber;
    CloseHandle(h); return d;
}

static void Size(unsigned long long b, wchar_t *out) { double g = b / 1e9; if (g >= 1000) swprintf(out, 40, L"%.1f TB", g / 1000); else swprintf(out, 40, L"%.0f GB", g); }

// The drives on each disk with their names, as Windows shows them: two disks of the same make and size look the same otherwise.
static void WhatsOn(int disk, const int *diskOf, wchar_t *out, int room) {
    int n = 0; out[0] = 0;
    for (int i = 0; i < 26; i++) {
        if (diskOf[i] != disk) continue;
        wchar_t rootp[8], name[60] = L"", one[80]; swprintf(rootp, 8, L"%lc:\\", L'A' + i); GetVolumeInformationW(rootp, name, 60, NULL, NULL, NULL, NULL, 0);
        swprintf(one, 80, L"%ls%lc:%ls%ls", n ? L", " : L"", L'A' + i, name[0] ? L" " : L"", name);
        if ((int)(wcslen(out) + wcslen(one)) + 6 >= room) { wcscat(out, L", ..."); return; }
        wcscat(out, one); n++;
    }
    if (!n) wcscpy(out, L"nothing Windows can read on it");
}

static void FindDisks(void) {
    nDisk = 0;
    if (demo) {
        const wchar_t *n[] = { L"Samsung SSD 990 PRO 1TB", L"WDC WD20EZAZ", L"Kingston DataTraveler" }; unsigned long long b[] = { 1000204886016ULL, 2000398934016ULL, 62008590336ULL };
        for (int i = 0; i < 3; i++) { wcscpy(disks[i].name, n[i]); disks[i].bytes = b[i]; disks[i].id = i; disks[i].removable = i == 2; wchar_t s[40]; Size(b[i], s); swprintf(disks[i].sub, 200, L"%ls  ·  %ls  ·  disk %d  ·  %ls", s, i == 0 ? L"NVMe SSD" : i == 1 ? L"Hard disk" : L"USB", i, i == 0 ? L"C: Windows" : i == 1 ? L"D: Games, E: Photos" : L"nothing Windows can read on it"); }
        nDisk = 3; return;
    }
    int own = DiskOfVolume(root[0]), diskOf[26]; DWORD letters = GetLogicalDrives();
    for (int i = 0; i < 26; i++) { wchar_t rp[8]; swprintf(rp, 8, L"%lc:\\", L'A' + i); diskOf[i] = (letters & (1u << i)) && (GetDriveTypeW(rp) == DRIVE_FIXED || GetDriveTypeW(rp) == DRIVE_REMOVABLE) ? DiskOfVolume(L'A' + i) : -1; }
    for (int d = 0; d < 32 && nDisk < MAXI; d++) {
        wchar_t p[40]; swprintf(p, 40, L"\\\\.\\PhysicalDrive%d", d);
        HANDLE h = CreateFileW(p, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL); if (h == INVALID_HANDLE_VALUE) continue;
        if (d != own) {
            Row *r = &disks[nDisk]; memset(r, 0, sizeof *r); r->id = d; DWORD got;
            GET_LENGTH_INFORMATION len; if (DeviceIoControl(h, IOCTL_DISK_GET_LENGTH_INFO, NULL, 0, &len, sizeof len, &got, NULL)) r->bytes = len.Length.QuadPart;
            else { DISK_GEOMETRY_EX g; if (DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, NULL, 0, &g, sizeof g, &got, NULL)) r->bytes = g.DiskSize.QuadPart; }
            char buf[1024] = { 0 }; STORAGE_PROPERTY_QUERY q = { StorageDeviceProperty, PropertyStandardQuery }; const wchar_t *bus = L"Disk";
            if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, &q, sizeof q, buf, sizeof buf - 1, &got, NULL)) {
                STORAGE_DEVICE_DESCRIPTOR *sd = (STORAGE_DEVICE_DESCRIPTOR *)buf; char nm[200] = "";
                if (sd->VendorIdOffset && buf[sd->VendorIdOffset]) { strncat(nm, buf + sd->VendorIdOffset, 60); strcat(nm, " "); }
                if (sd->ProductIdOffset) strncat(nm, buf + sd->ProductIdOffset, 100);
                char *e = nm + strlen(nm); while (e > nm && e[-1] == ' ') *--e = 0; char *s0 = nm; while (*s0 == ' ') s0++;
                MultiByteToWideChar(CP_ACP, 0, s0, -1, r->name, 159);
                r->removable = sd->RemovableMedia || sd->BusType == BusTypeUsb;
                bus = sd->BusType == 17 /* NVMe */ ? L"NVMe SSD" : sd->BusType == BusTypeUsb ? L"USB" : sd->BusType == BusTypeSata ? L"SATA" : sd->BusType == BusTypeSd || sd->BusType == BusTypeMmc ? L"Card" : L"Disk";
            }
            if (!r->name[0]) swprintf(r->name, 160, L"Disk %d", d);
            wchar_t s[40]; Size(r->bytes, s); wchar_t on[110]; WhatsOn(d, diskOf, on, 110); swprintf(r->sub, 200, L"%ls  ·  %ls  ·  disk %d  ·  %ls", s, bus, d, on);
            if (r->bytes >= 30000000000ULL) nDisk++; // Windows 11 needs room; smaller disks aren't offered
        }
        CloseHandle(h);
    }
    Log(L"disks offered: %d (the stick itself is disk %d)", nDisk, own);
}

static void FindEditions(void) {
    nEd = 0;
    if (demo) { const wchar_t *n[] = { L"Windows 11 Home", L"Windows 11 Pro", L"Windows 11 IoT Enterprise LTSC" }; for (int i = 0; i < 3; i++) { wcscpy(editions[i].name, n[i]); editions[i].id = i + 1; } nEd = 3; return; }
    if (!image[0]) return;
    wchar_t cmd[700]; swprintf(cmd, 700, L"dism.exe /English /Get-ImageInfo /ImageFile:\"%ls\"", image); Run(cmd, OnImageInfo);
    // Editions nobody plays on are left out of the list; if that leaves nothing, show them all.
    int k = 0; Row keep[MAXI];
    for (int i = 0; i < nEd; i++) if (!wcsstr(editions[i].name, L" N") && !wcsstr(editions[i].name, L"Education") && !wcsstr(editions[i].name, L"Single Language")) keep[k++] = editions[i];
    if (k) { memcpy(editions, keep, sizeof(Row) * k); nEd = k; }
}

// ---------------------------------------------------------------- the install itself (a worker thread)

static void KeepLog(void) { // on the stick, so "Report a problem" in SwitcherOS-Setup.exe on any PC can send it later
    if (!logf) return; fflush(logf); wchar_t p[MAX_PATH], q[MAX_PATH]; SYSTEMTIME t; GetLocalTime(&t);
    swprintf(q, MAX_PATH, L"%ls\\SwitcherOS\\reports", root); CreateDirectoryW(q, NULL);
    GetTempPathW(MAX_PATH, p); wcscat(p, L"switcher-setup.log"); swprintf(q, MAX_PATH, L"%ls\\SwitcherOS\\reports\\install-%04d%02d%02d-%02d%02d.log", root, t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute); CopyFileW(p, q, FALSE);
}
static void Fail(const wchar_t *what) { wcsncpy(errText, what, 599); Log(L"FAILED: %ls", what); KeepLog(); page = P_ERROR; sel = 0; working = 0; InvalidateRect(win, NULL, FALSE); }

static void FreeLetters(void) {
    DWORD used = GetLogicalDrives(); wchar_t pick[2]; int n = 0;
    for (wchar_t c = L'W'; c >= L'G' && n < 2; c--) if (!(used & (1u << (c - L'A')))) pick[n++] = c;
    if (n == 2) { letW = pick[0]; letS = pick[1]; }
}

static void CopyTree(const wchar_t *from, const wchar_t *to, const wchar_t *skip) { // skip: a folder directly inside that stays behind
    CreateDirectoryW(to, NULL); wchar_t pat[MAX_PATH]; swprintf(pat, MAX_PATH, L"%ls\\*", from);
    WIN32_FIND_DATAW fd; HANDLE h = FindFirstFileW(pat, &fd); if (h == INVALID_HANDLE_VALUE) return;
    do {
        if (!wcscmp(fd.cFileName, L".") || !wcscmp(fd.cFileName, L"..") || (skip && !_wcsicmp(fd.cFileName, skip))) continue;
        wchar_t a[MAX_PATH], b[MAX_PATH]; swprintf(a, MAX_PATH, L"%ls\\%ls", from, fd.cFileName); swprintf(b, MAX_PATH, L"%ls\\%ls", to, fd.cFileName);
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) CopyTree(a, b, NULL);
        else { CopyFileW(a, b, FALSE); SetFileAttributesW(b, FILE_ATTRIBUTE_NORMAL); }
    } while (FindNextFileW(h, &fd));
    FindClose(h);
}

static DWORD WINAPI Work(LPVOID unused) {
    (void)unused; wchar_t cmd[1200], p[MAX_PATH], q[MAX_PATH];
    if (demo) { for (step = 0; step < 5; step++) { for (percent = 0; percent <= 100; percent += step == 1 ? 2 : 20) { Sleep(60); InvalidateRect(win, NULL, FALSE); } } page = P_DONE; working = 0; InvalidateRect(win, NULL, FALSE); return 0; }
    int disk = disks[diskPick].id;
    // 1. the disk
    step = 0; percent = 0; InvalidateRect(win, NULL, FALSE); FreeLetters();
    GetTempPathW(MAX_PATH, p); wcscat(p, L"switcher-disk.txt"); FILE *f = _wfopen(p, L"w");
    if (!f) { Fail(L"Couldn't write the disk plan."); return 1; }
    fprintf(f, "select disk %d\nclean\n", disk);
    if (uefi) fprintf(f, "convert gpt\ncreate partition efi size=300\nformat quick fs=fat32 label=\"System\"\nassign letter=%c\ncreate partition msr size=16\ncreate partition primary\nformat quick fs=ntfs label=\"Windows\"\nassign letter=%c\n", (char)letS, (char)letW);
    else fprintf(f, "convert mbr\ncreate partition primary size=300\nformat quick fs=ntfs label=\"System\"\nactive\nassign letter=%c\ncreate partition primary\nformat quick fs=ntfs label=\"Windows\"\nassign letter=%c\n", (char)letS, (char)letW);
    fprintf(f, "exit\n"); fclose(f);
    swprintf(cmd, 1200, L"diskpart.exe /s \"%ls\"", p);
    if (Run(cmd, NULL) != 0) { Fail(L"The disk couldn't be prepared. It may be locked, failing, or in use."); return 1; }
    swprintf(p, MAX_PATH, L"%lc:\\", letW); if (!Exists(p)) { Fail(L"The new Windows partition didn't appear."); return 1; }
    // 2. Windows
    step = 1; percent = 0; InvalidateRect(win, NULL, FALSE);
    if (swm[0]) swprintf(cmd, 1200, L"dism.exe /English /Apply-Image /ImageFile:\"%ls\" /SWMFile:\"%ls\" /Index:%d /ApplyDir:%lc:\\", image, swm, editions[edPick].id, letW);
    else swprintf(cmd, 1200, L"dism.exe /English /Apply-Image /ImageFile:\"%ls\" /Index:%d /ApplyDir:%lc:\\", image, editions[edPick].id, letW);
    if (Run(cmd, OnDismProgress) != 0) { Fail(L"Windows couldn't be copied to the disk. The stick's Windows files may be damaged: make the stick again."); return 1; }
    // 3. start-up files
    step = 2; percent = 0; InvalidateRect(win, NULL, FALSE);
    swprintf(cmd, 1200, L"%lc:\\Windows\\System32\\bcdboot.exe %lc:\\Windows /s %lc: /f %ls", letW, letW, letS, uefi ? L"UEFI" : L"BIOS");
    if (Run(cmd, NULL) != 0) { swprintf(cmd, 1200, L"bcdboot.exe %lc:\\Windows /s %lc: /f %ls", letW, letS, uefi ? L"UEFI" : L"BIOS"); if (Run(cmd, NULL) != 0) { Fail(L"Windows was copied, but couldn't be made startable."); return 1; } }
    // 4. Switcher OS and the answers to Windows' first-start questions
    step = 3; percent = 0; InvalidateRect(win, NULL, FALSE);
    swprintf(p, MAX_PATH, L"%ls\\SwitcherOS", root); swprintf(q, MAX_PATH, L"%lc:\\SwitcherOS", letW); CopyTree(p, q, L"pe"); // not these pages: a stick started later on this PC would find them on the disk first
    swprintf(q, MAX_PATH, L"%lc:\\Windows\\Panther", letW); CreateDirectoryW(q, NULL);
    swprintf(p, MAX_PATH, L"%ls\\SwitcherOS\\setup\\first-start.xml", root); swprintf(q, MAX_PATH, L"%lc:\\Windows\\Panther\\unattend.xml", letW);
    if (!CopyFileW(p, q, FALSE)) { Fail(L"Switcher OS couldn't be copied to the new Windows."); return 1; }
    swprintf(q, MAX_PATH, L"%lc:\\SwitcherOS\\SwitcherOS-Setup.exe", letW); if (!Exists(q)) { Fail(L"SwitcherOS-Setup.exe is missing from the stick."); return 1; }
    // 5. done
    step = 4; percent = 100;
    if (logf) { fflush(logf); GetTempPathW(MAX_PATH, p); wcscat(p, L"switcher-setup.log"); swprintf(q, MAX_PATH, L"%lc:\\SwitcherOS\\install-from-stick.log", letW); CopyFileW(p, q, FALSE); }
    page = P_DONE; working = 0; InvalidateRect(win, NULL, FALSE);
    return 0;
}

// ---------------------------------------------------------------- drawing

#define RGBX(h) RGB(((h) >> 16) & 255, ((h) >> 8) & 255, (h) & 255)
#define INK RGBX(0x070d2b)
#define PANEL RGBX(0x0a1238)
#define TILE RGBX(0x1a2766)
#define TEXTC RGBX(0xf4f6ff)
#define MIST RGBX(0xb3bfec)
#define GO RGBX(0x23d366)
#define BLUE RGBX(0x1c5ce0)
#define RED RGBX(0xcf3026)
static int px(double v) { return (int)(v * S + 0.5); }

static void Box(HDC dc, int x, int y, int w, int h, COLORREF c, int r) { HBRUSH b = CreateSolidBrush(c); HPEN pn = CreatePen(PS_SOLID, 1, c); HGDIOBJ ob = SelectObject(dc, b), op = SelectObject(dc, pn); RoundRect(dc, x, y, x + w, y + h, r, r); SelectObject(dc, ob); SelectObject(dc, op); DeleteObject(b); DeleteObject(pn); }
static void Text(HDC dc, HFONT f, COLORREF c, int x, int y, int w, int h, const wchar_t *t, UINT fl) { RECT r = { x, y, x + w, y + h }; SelectObject(dc, f); SetTextColor(dc, c); SetBkMode(dc, TRANSPARENT); DrawTextW(dc, t, -1, &r, fl | DT_NOPREFIX); }

// The switches from the logo: four DIP switches on a little board, flipped as far as the install has come.
static void Switches(HDC dc, int x, int y, int on) {
    int w = px(46), h = px(96), g = px(14);
    Box(dc, x - px(18), y - px(18), 4 * w + 3 * g + px(36), h + px(36), RGBX(0x18235c), px(22));
    for (int i = 0; i < 4; i++) { int lit = i < on; Box(dc, x + i * (w + g), y, w, h, lit ? RGBX(0x0b8f42) : RGBX(0x25337c), px(12)); Box(dc, x + i * (w + g) + px(6), lit ? y + px(6) : y + h - px(6) - px(40), w - px(12), px(40), lit ? GO : MIST, px(8)); }
}

static void Hint(HDC dc, int *x, int y, int which, const wchar_t *label) { // which: 0 confirm, 1 back
    static const wchar_t *keys[4][2] = { { L"Enter", L"Esc" }, { L"A", L"B" }, { L"✕", L"○" }, { L"A", L"B" } };
    const wchar_t *k = keys[padKind][which]; int d = padKind ? px(44) : px(padKind == 0 && which == 0 ? 92 : 70);
    Box(dc, *x, y, d, px(44), RGBX(0x25337c), padKind ? px(44) : px(12)); Text(dc, fBold, TEXTC, *x, y, d, px(44), k, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    SIZE sz; SelectObject(dc, fText); GetTextExtentPoint32W(dc, label, (int)wcslen(label), &sz);
    Text(dc, fText, MIST, *x + d + px(12), y, sz.cx + 4, px(44), label, DT_VCENTER | DT_SINGLELINE); *x += d + px(12) + sz.cx + px(40);
}

static void List(HDC dc, Row *rows, int n, int top) {
    int rh = px(104), x = px(140), w = W - px(280), first = sel > 5 ? sel - 5 : 0;
    for (int i = first; i < n && i < first + 7; i++) {
        int y = top + (i - first) * (rh + px(12)); int on = i == sel;
        Box(dc, x, y, w, rh, on ? BLUE : TILE, px(22));
        Text(dc, fHead, TEXTC, x + px(36), y + (rows[i].sub[0] ? px(14) : 0), w - px(72), rows[i].sub[0] ? px(48) : rh, rows[i].name, DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
        if (rows[i].sub[0]) Text(dc, fText, on ? TEXTC : MIST, x + px(36), y + px(56), w - px(72), px(40), rows[i].sub, DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
    }
}

static void Paint(HDC dc) {
    RECT all = { 0, 0, W, H }; HBRUSH bg = CreateSolidBrush(INK); FillRect(dc, &all, bg); DeleteObject(bg);
    int x = px(140), hx = px(140), hy = H - px(110); wchar_t t[700];
    const wchar_t *title = L"", *sub = L"";
    switch (page) {
    case P_WELCOME: title = L"Set up Switcher OS"; sub = image[0] || demo ? L"This puts a fresh Windows and Switcher OS on this PC. Two questions, then it runs by itself." : L"This stick has no Windows on it (sources\\install.wim is missing). Make the stick again with SwitcherOS-Setup.exe."; break;
    case P_EDITION: title = L"Which Windows?"; sub = L"Pick the edition your licence is for. Not sure? A PC that came with Windows usually had Home."; break;
    case P_DISK: title = L"Where should it go?"; sub = nDisk ? L"Everything on the disk you pick will be erased." : L"No disk big enough was found. If your disk needs a driver, put it in SwitcherOS\\pe\\drivers on the stick."; break;
    case P_CONFIRM: title = L"Erase this disk and install?"; sub = L"Everything on it is deleted for good: Windows, games, saves, photos, every partition."; break;
    case P_WORK: title = L"Installing"; sub = L"Leave the stick in. This takes 5 to 20 minutes."; break;
    case P_DONE: title = L"Windows is on the disk"; sub = L"Take the stick out now. The PC restarts and finishes by itself; the next thing you see is Switcher OS."; break;
    case P_ERROR: title = L"That didn't work"; sub = errText; break;
    }
    Switches(dc, W - px(140) - px(46 * 4 + 14 * 3), px(96), page == P_WORK ? step : page == P_DONE ? 4 : page == P_ERROR ? 0 : page);
    Text(dc, fBig, TEXTC, x, px(90), W - px(560), px(96), title, DT_SINGLELINE | DT_VCENTER);
    Text(dc, fText, MIST, x, px(196), W - px(620), px(116), sub, DT_WORDBREAK); // as wide as the title: the switches are to the right
    int top = px(320);
    if (page == P_WELCOME) {
        Row r[2]; memset(r, 0, sizeof r); wcscpy(r[0].name, L"Install Windows with Switcher OS"); wcscpy(r[0].sub, L"Erases one disk that you choose next"); wcscpy(r[1].name, L"Use Windows' own setup instead"); wcscpy(r[1].sub, L"The normal Windows pages, with a keyboard and mouse");
        List(dc, r, 2, top); Hint(dc, &hx, hy, 0, L"Choose");
    } else if (page == P_EDITION) { List(dc, editions, nEd, top); Hint(dc, &hx, hy, 0, L"Choose"); Hint(dc, &hx, hy, 1, L"Back"); }
    else if (page == P_DISK) { List(dc, disks, nDisk, top); if (nDisk) Hint(dc, &hx, hy, 0, L"Choose"); Hint(dc, &hx, hy, 1, L"Back"); }
    else if (page == P_CONFIRM) {
        Box(dc, x, top, W - px(280), px(150), TILE, px(22));
        Text(dc, fHead, TEXTC, x + px(36), top + px(22), W - px(352), px(52), disks[diskPick].name, DT_SINGLELINE | DT_VCENTER | DT_END_ELLIPSIS);
        swprintf(t, 700, L"%ls   →   %ls", disks[diskPick].sub, editions[edPick].name); Text(dc, fText, MIST, x + px(36), top + px(80), W - px(352), px(44), t, DT_SINGLELINE | DT_VCENTER | DT_END_ELLIPSIS);
        int by = top + px(200), bw = W - px(280); Box(dc, x, by, bw, px(104), RGBX(0x47201c), px(22)); if (hold > 0) Box(dc, x, by, bw * hold / 100, px(104), RED, px(22));
        Text(dc, fHead, TEXTC, x, by, bw, px(104), padKind ? L"Hold to erase and install" : L"Hold Enter to erase and install", DT_CENTER | DT_VCENTER | DT_SINGLELINE);
        Hint(dc, &hx, hy, 0, L"Hold"); Hint(dc, &hx, hy, 1, L"Back");
    } else if (page == P_WORK) {
        for (int i = 0; i < 5; i++) {
            int y = top + i * px(84); COLORREF c = i < step ? GO : i == step ? TEXTC : RGBX(0x47549a);
            Box(dc, x, y + px(14), px(36), px(36), i < step ? GO : i == step ? BLUE : RGBX(0x25337c), px(36));
            if (i == step && percent > 0 && i == 1) swprintf(t, 700, L"%ls   %d%%", steps[i], percent); else wcscpy(t, steps[i]);
            Text(dc, i == step ? fHead : fText, c, x + px(64), y, W - px(400), px(64), t, DT_SINGLELINE | DT_VCENTER);
        }
        int by = top + 5 * px(84) + px(24), bw = W - px(280); int done = (step * 100 + (step == 1 ? percent : 50)) / 5; if (step == 1) done = 15 + percent * 70 / 100; else if (step > 1) done = 85 + (step - 1) * 5;
        Box(dc, x, by, bw, px(20), RGBX(0x18235c), px(20)); Box(dc, x, by, bw * done / 100 > px(20) ? bw * done / 100 : px(20), px(20), GO, px(20));
    } else if (page == P_DONE) {
        swprintf(t, 700, L"Restarting in %d", countdown); Row r[1]; memset(r, 0, sizeof r); wcscpy(r[0].name, L"Restart now"); wcscpy(r[0].sub, t); sel = 0; List(dc, r, 1, top); Hint(dc, &hx, hy, 0, L"Restart now");
    } else if (page == P_ERROR) {
        Row r[2]; memset(r, 0, sizeof r); wcscpy(r[0].name, L"Start again"); wcscpy(r[1].name, L"Use Windows' own setup instead"); wcscpy(r[1].sub, L"Nothing else is changed"); List(dc, r, 2, top); Hint(dc, &hx, hy, 0, L"Choose");
        Text(dc, fSmall, RGBX(0x47549a), x, hy - px(60), W - px(280), px(40), L"What went wrong is saved on the stick. To report it: open SwitcherOS-Setup.exe on any PC with the stick in, and choose Report a problem.", DT_SINGLELINE);
    }
    if (padKind == 0 && page != P_WORK) Text(dc, fSmall, RGBX(0x47549a), 0, hy, W - px(140), px(44), L"A wired controller works here too", DT_RIGHT | DT_VCENTER | DT_SINGLELINE);
}

// ---------------------------------------------------------------- input

enum { K_UP = 1, K_DOWN, K_OK, K_BACK };
static int Count(void) { return page == P_WELCOME || page == P_ERROR ? 2 : page == P_EDITION ? nEd : page == P_DISK ? nDisk : 1; }

static int armed;
static void Go(int to) { page = to; sel = 0; hold = 0; armed = 0; if (to == P_EDITION) sel = edPick; InvalidateRect(win, NULL, FALSE); }
static void StartWork(void) { if (working) return; working = 1; step = 0; percent = 0; Go(P_WORK); CloseHandle(CreateThread(NULL, 0, Work, NULL, 0, NULL)); }
static void Restart(void) { if (demo) { PostQuitMessage(0); return; } Run(L"wpeutil.exe reboot", NULL); ExitProcess(100); }

static void Press(int k) {
    if (page == P_WORK) return;
    if (k == K_UP && sel > 0) sel--; else if (k == K_DOWN && sel < Count() - 1) sel++;
    else if (k == K_OK) {
        switch (page) {
        case P_WELCOME: if (sel == 1) { Log(L"chose Windows' own setup"); PostQuitMessage(0); } else if (image[0] || demo) { if (!nEd) FindEditions(); if (nEd == 1) { edPick = 0; FindDisks(); Go(P_DISK); } else if (nEd) Go(P_EDITION); } break;
        case P_EDITION: edPick = sel; FindDisks(); Go(P_DISK); break;
        case P_DISK: if (nDisk) { diskPick = sel; Go(P_CONFIRM); } break;
        case P_DONE: Restart(); break;
        case P_ERROR: if (sel == 1) PostQuitMessage(0); else Go(P_WELCOME); break;
        }
    } else if (k == K_BACK) {
        if (page == P_EDITION) Go(P_WELCOME); else if (page == P_DISK) Go(nEd > 1 ? P_EDITION : P_WELCOME); else if (page == P_CONFIRM) { Go(P_DISK); sel = diskPick; }
    }
    InvalidateRect(win, NULL, FALSE);
}

// Controllers: PlayStation, Switch Pro and most others as plain HID. Xbox ones only if this Windows has XInput of its own (Windows PE has none).
typedef struct { WORD b; BYTE lt, rt; SHORT lx, ly, rx, ry; } XGP; typedef struct { DWORD n; XGP g; } XST;
static DWORD (WINAPI *XGet)(DWORD, XST *);
typedef struct { HANDLE h; OVERLAPPED ov; BYTE buf[128]; int len, kind, pending, rested, bits; void *prep; USHORT vid; wchar_t path[512]; } Pad;
// h is NULL in a free slot. A pad never moves to another slot: Windows writes into its buf while a read is pending.
// rested: it has been seen with its OK button up since it was plugged in. bits: its last known state.
#define MAXPADS 8
static Pad pads[MAXPADS]; static HMODULE hid;
typedef struct { USHORT Usage, UsagePage, InLen, OutLen, FeatLen, r[17], nLink, nInBtn, nInVal, nInIdx, x[6]; } HCAPS;
static BOOLEAN (WINAPI *HidD_GetPreparsedData)(HANDLE, void **); static LONG (WINAPI *HidP_GetCaps)(void *, HCAPS *);
static LONG (WINAPI *HidP_GetUsages)(int, USHORT, USHORT, USHORT *, ULONG *, void *, char *, ULONG); static LONG (WINAPI *HidP_GetUsageValue)(int, USHORT, USHORT, USHORT, ULONG *, void *, char *, ULONG);
static void (WINAPI *HidD_GetHidGuid)(GUID *); typedef struct { ULONG size; USHORT vid, pid, ver; } HATTR; static BOOLEAN (WINAPI *HidD_GetAttributes)(HANDLE, HATTR *);

// A Switch Pro controller says nothing over USB until it is greeted, and then in a form of its own (dekuNukem's Nintendo_Switch_Reverse_Engineering).
static void Greet(HANDLE h, int outLen) {
    static const BYTE hello[3][12] = { { 0x80, 0x02 }, { 0x80, 0x04 }, { 0x01, 0, 0, 0x01, 0x40, 0x40, 0, 0x01, 0x40, 0x40, 0x03, 0x30 } }; // handshake; stay on USB; send full reports
    BYTE b[128]; OVERLAPPED ov; if (outLen < 12 || outLen > (int)sizeof b) return;
    for (int i = 0; i < 3; i++) {
        memset(b, 0, sizeof b); memcpy(b, hello[i], 12); memset(&ov, 0, sizeof ov); ov.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL); DWORD got;
        if (!WriteFile(h, b, outLen, &got, &ov) && GetLastError() == ERROR_IO_PENDING && WaitForSingleObject(ov.hEvent, 200) != WAIT_OBJECT_0) { CancelIo(h); GetOverlappedResult(h, &ov, &got, TRUE); }
        CloseHandle(ov.hEvent); Sleep(50);
    }
}

static void ClosePad(Pad *p) {
    DWORD got; if (p->pending) { CancelIo(p->h); GetOverlappedResult(p->h, &p->ov, &got, TRUE); } // wait until Windows is done with buf
    CloseHandle(p->h); CloseHandle(p->ov.hEvent); memset(p, 0, sizeof *p);
}

// Looks for controllers that were plugged in since the last time. The ones already open stay open: closing and opening them
// again makes a button that is held look released for a moment and then pressed anew, which walked a held A up to the erase page and through it.
static void OpenPads(void) {
    if (!hid) return; GUID g; HidD_GetHidGuid(&g);
    HDEVINFO set = SetupDiGetClassDevsW(&g, NULL, NULL, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE); if (set == INVALID_HANDLE_VALUE) return;
    SP_DEVICE_INTERFACE_DATA d = { sizeof d };
    for (int i = 0; SetupDiEnumDeviceInterfaces(set, NULL, &g, i, &d); i++) {
        BYTE b[1024]; SP_DEVICE_INTERFACE_DETAIL_DATA_W *det = (void *)b; det->cbSize = sizeof *det;
        if (!SetupDiGetDeviceInterfaceDetailW(set, &d, det, sizeof b, NULL, NULL)) continue;
        Pad *p = NULL; int open = 0; for (int j = 0; j < MAXPADS; j++) { if (!pads[j].h) { if (!p) p = &pads[j]; } else if (!_wcsicmp(pads[j].path, det->DevicePath)) open = 1; }
        if (open) continue; if (!p) break;
        HANDLE h = CreateFileW(det->DevicePath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
        if (h == INVALID_HANDLE_VALUE) h = CreateFileW(det->DevicePath, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
        if (h == INVALID_HANDLE_VALUE) continue;
        void *prep; HCAPS c; HATTR a = { sizeof a };
        if (HidD_GetPreparsedData(h, &prep) && HidP_GetCaps(prep, &c) == 0x110000 && c.UsagePage == 1 && (c.Usage == 4 || c.Usage == 5) && c.InLen <= 128) {
            p->h = h; wcsncpy(p->path, det->DevicePath, 511); p->prep = prep; p->len = c.InLen; p->ov.hEvent = CreateEventW(NULL, TRUE, FALSE, NULL);
            HidD_GetAttributes(h, &a); p->vid = a.vid; p->kind = a.vid == 0x054C ? 2 : a.vid == 0x057E ? 3 : 1;
            if (a.vid == 0x057E && a.pid == 0x2009) Greet(h, c.OutLen);
        } else CloseHandle(h);
    }
    SetupDiDestroyDeviceInfoList(set);
}

static int lastBits = 0, repeatAt = 0, heldOk = 0;
static int armed = 0; // the erase page only counts a hold that STARTED on that page, never one carried over from choosing the disk
static void ReadReport(Pad *p) { // takes the buttons out of the report that just came in
    if (p->vid == 0x057E && (p->buf[0] == 0x30 || p->buf[0] == 0x21)) { // the Switch Pro's own form: its description to Windows doesn't match what it sends
        BYTE right = p->buf[3], left = p->buf[5]; p->bits = (left & 0x02 ? 1 : 0) | (left & 0x01 ? 2 : 0) | (right & 0x08 ? 4 : 0) | (right & 0x04 ? 8 : 0);
        if (!(p->bits & 4)) p->rested = 1; return;
    }
    USHORT u[32]; ULONG n = 32, v = 8; int b = p->bits; // a report of another kind says nothing about the buttons: they stay as they were
    if (HidP_GetUsages(0, 9, 0, u, &n, p->prep, (char *)p->buf, p->len) == 0x110000) {
        int ok = p->kind == 2 ? 2 : p->kind == 3 ? 2 : 1, back = p->kind == 2 ? 3 : p->kind == 3 ? 1 : 2; b &= ~(4 | 8);
        for (ULONG k = 0; k < n; k++) { if (u[k] == ok) b |= 4; if (u[k] == back) b |= 8; }
        if (!(b & 4)) p->rested = 1;
    }
    if (HidP_GetUsageValue(0, 1, 0, 0x39, &v, p->prep, (char *)p->buf, p->len) == 0x110000) { b &= ~(1 | 2); if (v == 0 || v == 1 || v == 7) b |= 1; if (v >= 3 && v <= 5) b |= 2; }
    p->bits = b;
}

static int ReadPads(void) { // bits: 1 up, 2 down, 4 ok, 8 back, 16 ok on a controller that was seen with ok up since it was plugged in
    static int xRested[4]; int bits = 0;
    if (XGet) for (DWORD i = 0; i < 4; i++) { XST s; if (XGet(i, &s) != 0) xRested[i] = 0; else { if (s.g.b & 1 || s.g.ly > 16000) bits |= 1; if (s.g.b & 2 || s.g.ly < -16000) bits |= 2; if (!(s.g.b & 0x1000)) xRested[i] = 1; else bits |= xRested[i] ? 4 | 16 : 4; if (s.g.b & 0x2000) bits |= 8; if (bits) padKind = 1; } }
    for (int i = 0; i < MAXPADS; i++) {
        Pad *p = &pads[i]; DWORD got = 0; int gone = 0; if (!p->h) continue;
        for (int guard = 0; guard < 8; guard++) {
            if (!p->pending) { ResetEvent(p->ov.hEvent); if (ReadFile(p->h, p->buf, p->len, &got, &p->ov)) p->pending = 2; else if (GetLastError() == ERROR_IO_PENDING) p->pending = 1; else { gone = 1; break; } }
            if (p->pending == 1 && !GetOverlappedResult(p->h, &p->ov, &got, FALSE)) { if (GetLastError() != ERROR_IO_INCOMPLETE) { p->pending = 0; gone = 1; } break; }
            p->pending = 0; ReadReport(p); // every report, not just the last: a release can be followed by one without buttons
        }
        if (gone) { ClosePad(p); continue; } // unplugged: nothing on it is held any more. OpenPads finds it again when it's back
        if (p->bits) padKind = p->kind; bits |= p->bits; if ((p->bits & 4) && p->rested) bits |= 16;
    }
    return bits;
}

static void Tick(void) {
    static int n = 0; if ((n++ & 127) == 0 && page != P_WORK) OpenPads();
    int bits = ReadPads(), enter = (GetAsyncKeyState(VK_RETURN) & 0x8000) != 0; heldOk = enter && GetForegroundWindow() == win;
    int now = (int)GetTickCount();
    if (page == P_CONFIRM) {
        if (!((bits & 4) || enter)) armed = 1;
        if (((bits & 16) || heldOk) && armed) { hold += 3; if (hold >= 100) { hold = 0; StartWork(); } InvalidateRect(win, NULL, FALSE); }
        else if (hold) { hold = 0; InvalidateRect(win, NULL, FALSE); }
        if ((bits & 8) && !(lastBits & 8)) Press(K_BACK);
    } else {
        int fresh = bits & ~lastBits;
        if (fresh & 1) { Press(K_UP); repeatAt = now + 400; } else if (fresh & 2) { Press(K_DOWN); repeatAt = now + 400; }
        else if ((bits & 3) && now > repeatAt) { Press(bits & 1 ? K_UP : K_DOWN); repeatAt = now + 130; }
        if (fresh & 4) Press(K_OK); if (fresh & 8) Press(K_BACK);
    }
    lastBits = bits;
    if (page == P_DONE) { static int last = 0; if (!last) last = now; if (now - last >= 1000) { last = now; if (--countdown <= 0) Restart(); InvalidateRect(win, NULL, FALSE); } }
}

static LRESULT CALLBACK Proc(HWND h, UINT m, WPARAM w, LPARAM l) {
    switch (m) {
    case WM_PAINT: { PAINTSTRUCT ps; HDC dc = BeginPaint(h, &ps); HDC mem = CreateCompatibleDC(dc); HBITMAP bmp = CreateCompatibleBitmap(dc, W, H); HGDIOBJ old = SelectObject(mem, bmp); Paint(mem); BitBlt(dc, 0, 0, W, H, mem, 0, 0, SRCCOPY); SelectObject(mem, old); DeleteObject(bmp); DeleteDC(mem); EndPaint(h, &ps); return 0; }
    case WM_ERASEBKGND: return 1;
    case WM_TIMER: Tick(); return 0;
    case WM_KEYDOWN: padKind = 0;
        if (w == VK_UP) Press(K_UP); else if (w == VK_DOWN) Press(K_DOWN); else if ((w == VK_RETURN || w == VK_SPACE) && !(l & 0x40000000) && page != P_CONFIRM) Press(K_OK); else if (w == VK_ESCAPE || w == VK_BACK) Press(K_BACK);
        return 0;
    case WM_DESTROY: PostQuitMessage(0); return 0;
    }
    return DefWindowProcW(h, m, w, l);
}

static HFONT Font(int size, int weight) { return CreateFontW(-px(size), 0, 0, 0, weight, 0, 0, 0, DEFAULT_CHARSET, 0, 0, CLEARTYPE_QUALITY, 0, L"SW Main"); }

static void SaveBmp(const wchar_t *path) {
    HDC screen = GetDC(NULL), mem = CreateCompatibleDC(screen); BITMAPINFO bi = { { sizeof(BITMAPINFOHEADER), W, -H, 1, 24, BI_RGB } }; void *bits;
    HBITMAP bmp = CreateDIBSection(mem, &bi, DIB_RGB_COLORS, &bits, NULL, 0); HGDIOBJ old = SelectObject(mem, bmp); Paint(mem); GdiFlush();
    int stride = (W * 3 + 3) & ~3; BITMAPFILEHEADER fh = { 0x4D42, sizeof fh + sizeof bi.bmiHeader + stride * H, 0, 0, sizeof fh + sizeof bi.bmiHeader };
    FILE *f = _wfopen(path, L"wb"); if (f) { fwrite(&fh, sizeof fh, 1, f); fwrite(&bi.bmiHeader, sizeof bi.bmiHeader, 1, f); fwrite(bits, stride * H, 1, f); fclose(f); }
    SelectObject(mem, old); DeleteObject(bmp); DeleteDC(mem); ReleaseDC(NULL, screen);
}

int WINAPI wWinMain(HINSTANCE inst, HINSTANCE prev, LPWSTR cmdline, int show) {
    (void)prev; (void)show; int argc; LPWSTR *argv = CommandLineToArgvW(GetCommandLineW(), &argc); const wchar_t *shot = NULL; (void)cmdline;
    for (int i = 1; i < argc; i++) { if (!wcscmp(argv[i], L"--demo")) demo = 1; else if (!wcscmp(argv[i], L"--shot") && i + 1 < argc) { shot = argv[++i]; demo = 1; } }
    wchar_t exe[MAX_PATH], p[MAX_PATH]; GetModuleFileNameW(NULL, exe, MAX_PATH);
    wchar_t *s = wcsrchr(exe, L'\\'); if (s) *s = 0; wcscpy(root, exe); for (int i = 0; i < 2; i++) { s = wcsrchr(root, L'\\'); if (s) *s = 0; }  // <stick>\SwitcherOS\pe -> <stick>
    HKEY k; inPE = RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Control\\MiniNT", 0, KEY_READ, &k) == 0; if (inPE) RegCloseKey(k);
    if (!inPE && !demo) { MessageBoxW(NULL, L"This program installs Windows from a Switcher OS install stick and only runs when a PC is started from that stick.\n\nTo look at its pages, start it with --demo.", L"Switcher OS", MB_ICONINFORMATION); return 2; }
    if (!demo) { GetTempPathW(MAX_PATH, p); wcscat(p, L"switcher-setup.log"); logf = _wfopen(p, L"w, ccs=UTF-8"); }
    FIRMWARE_TYPE ft = FirmwareTypeUefi; if (GetFirmwareType(&ft)) uefi = ft != FirmwareTypeBios; Log(L"stick: %ls, firmware: %ls", root, uefi ? L"UEFI" : L"BIOS");
    if (!demo) {
        // Drivers on the stick (SwitcherOS\pe\drivers\<any>\*.inf) are loaded first: a disk controller driver you added, for example.
        swprintf(p, MAX_PATH, L"%ls\\drivers\\*", exe); WIN32_FIND_DATAW fd, fi; HANDLE h = FindFirstFileW(p, &fd);
        if (h != INVALID_HANDLE_VALUE) { do { if (fd.cFileName[0] == L'.' || !(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) continue; wchar_t q[MAX_PATH], cmd[700]; swprintf(q, MAX_PATH, L"%ls\\drivers\\%ls\\*.inf", exe, fd.cFileName); HANDLE hi = FindFirstFileW(q, &fi); if (hi == INVALID_HANDLE_VALUE) continue; do { swprintf(cmd, 700, L"drvload.exe \"%ls\\drivers\\%ls\\%ls\"", exe, fd.cFileName, fi.cFileName); Run(cmd, NULL); } while (FindNextFileW(hi, &fi)); FindClose(hi); } while (FindNextFileW(h, &fd)); FindClose(h); }
        FindImage(); Log(L"image: %ls", image[0] ? image : L"(none)");
    }
    swprintf(p, MAX_PATH, L"%ls\\main-r.ttf", exe); AddFontResourceExW(p, FR_PRIVATE, 0); swprintf(p, MAX_PATH, L"%ls\\main-b.ttf", exe); AddFontResourceExW(p, FR_PRIVATE, 0);
    const wchar_t *xi[] = { L"xinput1_4.dll", L"xinput1_3.dll", L"xinput9_1_0.dll" }; for (int i = 0; i < 3 && !XGet; i++) { HMODULE m = LoadLibraryW(xi[i]); /* only Windows' own copy: one copied onto the stick from a full Windows quits this program at its first call here */ if (m) XGet = (void *)GetProcAddress(m, "XInputGetState"); }
    hid = LoadLibraryW(L"hid.dll");
    if (hid) { HidD_GetPreparsedData = (void *)GetProcAddress(hid, "HidD_GetPreparsedData"); HidP_GetCaps = (void *)GetProcAddress(hid, "HidP_GetCaps"); HidP_GetUsages = (void *)GetProcAddress(hid, "HidP_GetUsages"); HidP_GetUsageValue = (void *)GetProcAddress(hid, "HidP_GetUsageValue"); HidD_GetHidGuid = (void *)GetProcAddress(hid, "HidD_GetHidGuid"); HidD_GetAttributes = (void *)GetProcAddress(hid, "HidD_GetAttributes"); if (!HidD_GetPreparsedData || !HidP_GetCaps || !HidP_GetUsages || !HidP_GetUsageValue || !HidD_GetHidGuid || !HidD_GetAttributes) hid = NULL; }
    Log(L"controllers: XInput %ls, HID %ls", XGet ? L"yes" : L"no", hid ? L"yes" : L"no");
    W = GetSystemMetrics(SM_CXSCREEN); H = GetSystemMetrics(SM_CYSCREEN); if (shot) { W = 1920; H = 1080; }
    S = H / 1080.0; if (W / 1920.0 < S) S = W / 1920.0; if (S < 0.6) S = 0.6;
    fBig = Font(64, 700); fHead = Font(34, 600); fText = Font(27, 400); fSmall = Font(23, 400); fBold = Font(24, 700);
    if (shot) {
        CreateDirectoryW(shot, NULL); FindEditions(); FindDisks(); const wchar_t *names[] = { L"1-welcome", L"2-edition", L"3-disk", L"4-confirm", L"5-installing", L"6-done", L"7-error" };
        for (int i = 0; i < P_COUNT; i++) { page = i; sel = i == P_EDITION ? 1 : 0; edPick = 1; diskPick = 0; hold = i == P_CONFIRM ? 45 : 0; step = 1; percent = 62; padKind = i % 2 ? 1 : (i == 4 ? 2 : 0); wcscpy(errText, L"Windows couldn't be copied to the disk. The stick's Windows files may be damaged: make the stick again."); swprintf(p, MAX_PATH, L"%ls\\%ls.bmp", shot, names[i]); SaveBmp(p); }
        return 0;
    }
    WNDCLASSW wc = { 0 }; wc.lpfnWndProc = Proc; wc.hInstance = inst; wc.lpszClassName = L"SwitcherPE"; wc.hCursor = LoadCursorW(NULL, IDC_ARROW); RegisterClassW(&wc);
    win = CreateWindowExW(demo ? 0 : WS_EX_TOPMOST, L"SwitcherPE", L"Switcher OS", WS_POPUP | WS_VISIBLE, 0, 0, W, H, NULL, NULL, inst, NULL);
    SetForegroundWindow(win); SetFocus(win); SetTimer(win, 1, 33, NULL);
    MSG msg; while (GetMessageW(&msg, NULL, 0, 0) > 0) { TranslateMessage(&msg); DispatchMessageW(&msg); }
    if (logf) fclose(logf);
    return 0;
}
