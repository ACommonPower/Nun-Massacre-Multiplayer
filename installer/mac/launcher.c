#include <CoreFoundation/CoreFoundation.h>
#include <mach-o/dyld.h>
#include <pwd.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

static int there(const char *p) { struct stat s; return stat(p, &s) == 0; }
static void say(const char *text)
{
    CFStringRef t = CFStringCreateWithCString(NULL, text, kCFStringEncodingUTF8);
    CFUserNotificationDisplayAlert(0, kCFUserNotificationStopAlertLevel, NULL, NULL, NULL, CFSTR("Nun Massacre Multiplayer"), t, NULL, NULL, NULL, NULL);
}

int main(int argc, char **argv)
{
    char self[4096], real[4096], game[4200], home[4096], lib[4200], dll[4300]; uint32_t n = sizeof self;
    if (_NSGetExecutablePath(self, &n) != 0 || !realpath(self, real)) return 1;
    *strrchr(real, '/') = 0; snprintf(game, sizeof game, "%s/Nun Massacre", real);
    const char *set = getenv("NUNMP_HOME"); struct passwd *pw = getpwuid(getuid());
    if (set) snprintf(home, sizeof home, "%s", set);
    else snprintf(home, sizeof home, "%s/Library/Application Support/Nun Massacre Multiplayer", pw ? pw->pw_dir : getenv("HOME"));
    snprintf(lib, sizeof lib, "%s/libdoorstop.dylib", home); snprintf(dll, sizeof dll, "%s/BepInEx/core/BepInEx.Preloader.dll", home);
    if (!there(game) || !there(lib) || !there(dll)) { say("Some files are missing. Please run \"Install (Mac)\" once more."); return 1; }

    setenv("DOORSTOP_ENABLED", "1", 1); setenv("DOORSTOP_TARGET_ASSEMBLY", dll, 1); setenv("DOORSTOP_IGNORE_DISABLED_ENV", "0", 1);
    setenv("DOORSTOP_MONO_DEBUG_ENABLED", "0", 1); setenv("DOORSTOP_MONO_DEBUG_SUSPEND", "0", 1);
    const char *had = getenv("DYLD_INSERT_LIBRARIES"); char all[9000];
    if (had && *had) snprintf(all, sizeof all, "%s:%s", lib, had); else snprintf(all, sizeof all, "%s", lib);
    setenv("DYLD_INSERT_LIBRARIES", all, 1);
    chdir(home);
    argv[0] = game; execv(game, argv);
    say("The game could not be started."); return 1;
}
