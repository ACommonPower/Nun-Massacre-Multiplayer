#import <Cocoa/Cocoa.h>

static NSString *const Name = @"Nun Massacre Multiplayer";

@interface Key : NSButton
@property BOOL over;
@end
@implementation Key
- (void)updateTrackingAreas { for (NSTrackingArea *t in self.trackingAreas.copy) [self removeTrackingArea:t]; [self addTrackingArea:[[NSTrackingArea alloc] initWithRect:self.bounds options:NSTrackingMouseEnteredAndExited | NSTrackingActiveAlways owner:self userInfo:nil]]; }
- (void)mouseEntered:(NSEvent *)e { self.over = YES; self.needsDisplay = YES; }
- (void)mouseExited:(NSEvent *)e { self.over = NO; self.needsDisplay = YES; }
- (void)drawRect:(NSRect)r
{
    BOOL hot = self.enabled && (self.over || self.highlighted); NSColor *ink = self.enabled ? NSColor.whiteColor : [NSColor colorWithWhite:0.35 alpha:1];
    [(hot ? [NSColor colorWithRed:0.62 green:0.03 blue:0.04 alpha:1] : NSColor.blackColor) setFill]; NSRectFill(self.bounds);
    [ink setStroke]; NSBezierPath *b = [NSBezierPath bezierPathWithRect:NSInsetRect(self.bounds, 1, 1)]; b.lineWidth = 2; [b stroke];
    NSDictionary *a = @{NSFontAttributeName: [NSFont fontWithName:@"Menlo-Bold" size:14], NSForegroundColorAttributeName: ink}; NSSize s = [self.title sizeWithAttributes:a];
    [self.title drawAtPoint:NSMakePoint((self.bounds.size.width - s.width) / 2, (self.bounds.size.height - s.height) / 2) withAttributes:a];
}
@end

@interface Installer : NSObject <NSApplicationDelegate>
@property NSWindow *window; @property NSTextField *say; @property Key *go, *other, *take; @property NSString *game, *app, *note;
@end
@implementation Installer
- (Key *)key:(NSString *)t x:(CGFloat)x w:(CGFloat)w do:(SEL)what
{
    Key *k = [[Key alloc] initWithFrame:NSMakeRect(x, 28, w, 42)]; k.title = t; k.target = self; k.action = what; k.bordered = NO; [self.window.contentView addSubview:k]; return k;
}
- (NSString *)installed
{
    NSString *over = NSProcessInfo.processInfo.environment[@"NUNMP_APPS"];
    for (NSString *d in over ? @[over] : @[@"/Applications", [NSHomeDirectory() stringByAppendingPathComponent:@"Applications"]]) { NSString *p = [d stringByAppendingFormat:@"/%@.app", Name]; if ([NSFileManager.defaultManager fileExistsAtPath:p]) return p; }
    return nil;
}
- (NSString *)home { return NSProcessInfo.processInfo.environment[@"NUNMP_HOME"] ?: [NSHomeDirectory() stringByAppendingFormat:@"/Library/Application Support/%@", Name]; }

- (void)applicationDidFinishLaunching:(NSNotification *)n
{
    CGFloat W = 640; NSRect r = NSMakeRect(0, 0, W, 272 + 170);
    self.window = [[NSWindow alloc] initWithContentRect:r styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskMiniaturizable backing:NSBackingStoreBuffered defer:NO];
    self.window.title = Name; self.window.backgroundColor = NSColor.blackColor; if (@available(macOS 10.14, *)) self.window.appearance = [NSAppearance appearanceNamed:NSAppearanceNameDarkAqua]; self.window.releasedWhenClosed = NO;
    NSImageView *v = [[NSImageView alloc] initWithFrame:NSMakeRect(0, 170, W, 272)]; v.image = [[NSImage alloc] initWithContentsOfFile:[NSBundle.mainBundle pathForResource:@"banner" ofType:@"png"]]; v.imageScaling = NSImageScaleAxesIndependently; [self.window.contentView addSubview:v];
    self.say = [NSTextField wrappingLabelWithString:@""]; self.say.frame = NSMakeRect(28, 80, W - 56, 82); self.say.font = [NSFont fontWithName:@"Menlo" size:13]; self.say.textColor = NSColor.whiteColor; self.say.selectable = NO; [self.window.contentView addSubview:self.say];
    self.go = [self key:@"INSTALL" x:28 w:184 do:@selector(install)]; self.other = [self key:@"OTHER GAME" x:228 w:184 do:@selector(pick)]; self.take = [self key:@"REMOVE" x:428 w:184 do:@selector(removeIt)];
    [self ready]; [self.window center]; [self.window makeKeyAndOrderFront:nil]; [NSApp activateIgnoringOtherApps:YES];
#ifdef SHOTS
    [self shot:1]; [self install]; __block int left = 60; [NSTimer scheduledTimerWithTimeInterval:0.5 repeats:YES block:^(NSTimer *t) { if (left == 59) [self shot:2]; if (self.app || --left == 0) { [t invalidate]; [self shot:3]; [NSApp terminate:nil]; } }];
#endif
}
#ifdef SHOTS
- (void)shot:(int)n { NSView *v = self.window.contentView; [v display]; NSBitmapImageRep *b = [v bitmapImageRepForCachingDisplayInRect:v.bounds]; [NSColor.blackColor set]; [v cacheDisplayInRect:v.bounds toBitmapImageRep:b]; [[b representationUsingType:NSBitmapImageFileTypePNG properties:@{}] writeToFile:[NSString stringWithFormat:@"%s/w%d.png", getenv("SHOTS"), n] atomically:YES]; }
#endif
- (BOOL)applicationShouldTerminateAfterLastWindowClosed:(NSApplication *)a { return YES; }
- (void)ready
{
    NSString *p = self.installed; self.app = nil; self.go.title = @"INSTALL"; self.take.enabled = p != nil;
    self.say.stringValue = p ? @"Installed." : @"";
}
- (void)busy:(BOOL)b { self.go.enabled = self.other.enabled = !b; self.take.enabled = !b && self.installed; }

- (void)install
{
    if (self.app) { [NSWorkspace.sharedWorkspace openURL:[NSURL fileURLWithPath:self.app]]; [NSApp performSelector:@selector(terminate:) withObject:nil afterDelay:1]; return; }
    [self busy:YES]; self.say.stringValue = @"Looking for the game..."; self.note = nil;
    NSTask *t = [NSTask new]; t.launchPath = @"/bin/bash"; NSString *sh = [NSBundle.mainBundle pathForResource:@"install" ofType:@"sh"]; t.arguments = self.game ? @[sh, self.game] : @[sh];
    NSMutableDictionary *e = NSProcessInfo.processInfo.environment.mutableCopy; e[@"NUNMP_UI"] = @"1"; t.environment = e; NSPipe *p = [NSPipe pipe]; t.standardOutput = p; t.standardError = [NSFileHandle fileHandleWithNullDevice];
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
        [t launch]; NSMutableString *all = [NSMutableString new]; NSData *d; __block NSString *app = nil; __block NSString *last = @"";
        while ((d = p.fileHandleForReading.availableData).length)
        {
            [all appendString:[[NSString alloc] initWithData:d encoding:NSUTF8StringEncoding] ?: @""]; NSRange nl;
            while ((nl = [all rangeOfString:@"\n"]).location != NSNotFound)
            {
                NSString *l = [[all substringToIndex:nl.location] stringByTrimmingCharactersInSet:NSCharacterSet.whitespaceCharacterSet]; [all deleteCharactersInRange:NSMakeRange(0, nl.location + 1)]; if (!l.length) continue;
                if ([l hasPrefix:@"APP "]) { app = [l substringFromIndex:4]; continue; }
                if ([l hasPrefix:@"NOTE "]) { NSString *n = [l substringFromIndex:6]; dispatch_async(dispatch_get_main_queue(), ^{ self.note = n; }); continue; }
                last = l; dispatch_async(dispatch_get_main_queue(), ^{ self.say.stringValue = l; });
            }
        }
        [t waitUntilExit]; int code = t.terminationStatus;
        dispatch_async(dispatch_get_main_queue(), ^{
            if (code == 0 && app) { self.app = app; self.go.title = @"PLAY"; self.say.stringValue = [@"Installed." stringByAppendingString:self.note ? [@"\n\n" stringByAppendingString:self.note] : @""]; }
            else self.say.stringValue = last.length ? last : @"That did not work.";
            [self busy:NO]; self.go.needsDisplay = YES;
        });
    });
}
- (void)pick
{
    NSOpenPanel *o = [NSOpenPanel openPanel]; o.message = @"Where is your Nun Massacre game?"; o.allowedFileTypes = @[@"app"]; o.directoryURL = [NSURL fileURLWithPath:@"/Applications"];
    if ([o runModal] == NSModalResponseOK) { self.game = o.URL.path; self.app = nil; self.go.title = @"INSTALL"; self.go.needsDisplay = YES; self.say.stringValue = [@"Game: " stringByAppendingString:self.game]; }
}
- (void)removeIt
{
    NSString *p = self.installed; if (!p) return; NSAlert *a = [NSAlert new]; a.messageText = @"Remove Nun Massacre Multiplayer?"; [a addButtonWithTitle:@"Remove"]; [a addButtonWithTitle:@"Cancel"];
    if ([a runModal] != NSAlertFirstButtonReturn) return; NSMutableArray *u = [NSMutableArray arrayWithObject:[NSURL fileURLWithPath:p]]; if ([NSFileManager.defaultManager fileExistsAtPath:self.home]) [u addObject:[NSURL fileURLWithPath:self.home]];
    [NSWorkspace.sharedWorkspace recycleURLs:u completionHandler:^(NSDictionary *d, NSError *e) { dispatch_async(dispatch_get_main_queue(), ^{ [self ready]; self.say.stringValue = e ? e.localizedDescription : @"Removed."; }); }];
}
@end

int main(void) { @autoreleasepool { NSApplication *a = NSApplication.sharedApplication; Installer *i = [Installer new]; a.delegate = i; a.activationPolicy = NSApplicationActivationPolicyRegular; [a run]; } return 0; }
