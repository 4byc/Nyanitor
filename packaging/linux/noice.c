/* Stands in for libICE inside the AppImage. Avalonia always asks libICE for a session manager, even when that is
   switched off (X11Platform.cs, 12.2.2), and can't start without the library. "0" means: no session manager. */
int IceAddConnectionWatch(void *watch, void *data) { (void)watch; (void)data; return 0; }
