import sys, io

def probe(path, needles):
    d = open(path, 'rb').read()
    print("=== %s (%d bytes) ===" % (path, len(d)))
    for s in needles:
        u16 = s.encode('utf-16-le') in d
        u8 = s.encode('utf-8') in d
        print("  %-24s utf16=%-5s utf8=%-5s" % (s, u16, u8))
    return d

needles = [
    'mirror-url.txt', 'local-mode.txt', 'MirrorUrlStore', 'LocalModeStore',
    'toggl_set_mirror_url', 'toggl_mirror_url', 'toggl_set_local_mode',
    'mirrorUrlTextBox', 's_mirror', 'normalize_mirror_url', 'MIRROR',
]

probe(r'D:\TogglDesktop\TogglDesktop.exe', needles)
print()
probe(r'D:\TogglDesktop\TogglDesktopDLL.dll', needles)
