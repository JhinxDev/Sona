# Settings for dmgbuild: how the installer window looks.
app = defines["app"]  # noqa: F821
files = [app]
symlinks = {"Applications": "/Applications"}
background = defines["background"]  # noqa: F821
format = "UDZO"
filesystem = "APFS"
window_rect = ((240, 160), (640, 400))
default_view = "icon-view"
show_status_bar = False
show_tab_view = False
show_toolbar = False
show_pathbar = False
show_sidebar = False
icon_size = 112
text_size = 13
icon_locations = {"Sona.app": (176, 188), "Applications": (464, 188)}
hide_extension = ["Sona.app"]
