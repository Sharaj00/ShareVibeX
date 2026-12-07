#include <gio/gio.h>
#include <gio/gunixfdlist.h>
#include <gst/app/gstappsink.h>
#include <gst/video/video.h>
#include <signal.h>
#include <stdio.h>
#include <sys/prctl.h>
#include <unistd.h>

#define PORTAL "org.freedesktop.portal.Desktop"
#define DESKTOP "/org/freedesktop/portal/desktop"
#define SCREENCAST "org.freedesktop.portal.ScreenCast"
#define REQUEST_INTERFACE "org.freedesktop.portal.Request"
#define SESSION_INTERFACE "org.freedesktop.portal.Session"
#define TIMEOUT 120

static volatile sig_atomic_t stopping;

static void stop(int signal_number) {
    (void)signal_number;
    stopping = 1;
}

static void portal_closed(GDBusConnection *bus, const gchar *sender, const gchar *path,
                          const gchar *interface, const gchar *signal_name, GVariant *args, gpointer data) {
    (void)bus; (void)sender; (void)path; (void)interface; (void)signal_name; (void)args; (void)data;
    stopping = 1;
}

typedef struct {
    GMainLoop *loop;
    GVariant *results;
    guint status;
} Request;

static void response(GDBusConnection *bus, const gchar *sender, const gchar *path,
                     const gchar *interface, const gchar *signal_name, GVariant *args, gpointer data) {
    (void)bus; (void)sender; (void)path; (void)interface; (void)signal_name;
    Request *request = data;
    g_variant_get(args, "(u@a{sv})", &request->status, &request->results);
    g_main_loop_quit(request->loop);
}

static gboolean request_tick(gpointer data) {
    Request *request = data;
    if (stopping) g_main_loop_quit(request->loop);
    return G_SOURCE_CONTINUE;
}

static gboolean request_timeout(gpointer data) {
    g_main_loop_quit(((Request *)data)->loop);
    return G_SOURCE_CONTINUE;
}

static GVariant *request(GDBusConnection *bus, const char *method, const char *token,
                         GVariant *args, GError **error) {
    g_autofree char *sender = g_strdup(g_dbus_connection_get_unique_name(bus) + 1);
    g_strdelimit(sender, ".", '_');
    g_autofree char *expected = g_strdup_printf(DESKTOP "/request/%s/%s", sender, token);
    Request pending = { .loop = g_main_loop_new(NULL, FALSE), .status = 2 };
    guint subscription = g_dbus_connection_signal_subscribe(bus, PORTAL, REQUEST_INTERFACE,
        "Response", expected, NULL, G_DBUS_SIGNAL_FLAGS_NONE, response, &pending, NULL);
    g_autoptr(GVariant) reply = g_dbus_connection_call_sync(bus, PORTAL, DESKTOP, SCREENCAST,
        method, args, G_VARIANT_TYPE("(o)"), G_DBUS_CALL_FLAGS_NONE, 15000, NULL, error);
    if (reply) {
        const char *actual;
        g_variant_get(reply, "(&o)", &actual);
        if (g_str_equal(expected, actual) && !stopping) {
            guint interrupt = g_timeout_add(100, request_tick, &pending);
            guint timeout = g_timeout_add_seconds(TIMEOUT, request_timeout, &pending);
            g_main_loop_run(pending.loop);
            g_source_remove(timeout);
            g_source_remove(interrupt);
        }
        if (!pending.results)
            g_dbus_connection_call(bus, PORTAL, actual, REQUEST_INTERFACE, "Close", NULL,
                NULL, G_DBUS_CALL_FLAGS_NONE, 2000, NULL, NULL, NULL);
        if (!pending.results || pending.status != 0)
            g_set_error(error, G_IO_ERROR, G_IO_ERROR_FAILED, "%s",
                pending.status == 1 ? "Capture canceled." :
                pending.results ? "The desktop portal denied or failed to open screen sharing." :
                "The desktop portal did not answer the screen sharing request.");
    }
    g_dbus_connection_signal_unsubscribe(bus, subscription);
    g_main_loop_unref(pending.loop);
    if (pending.status == 1) {
        g_clear_pointer(&pending.results, g_variant_unref);
        return NULL;
    }
    if (pending.status != 0) g_clear_pointer(&pending.results, g_variant_unref);
    return pending.results;
}

static char *new_token(void) {
    char *uuid = g_uuid_string_random();
    return g_strdelimit(uuid, "-", '_');
}

static guint32 portal_property(GDBusConnection *bus, const char *name, guint32 fallback) {
    g_autoptr(GVariant) reply = g_dbus_connection_call_sync(bus, PORTAL, DESKTOP,
        "org.freedesktop.DBus.Properties", "Get", g_variant_new("(ss)", SCREENCAST, name),
        G_VARIANT_TYPE("(v)"), G_DBUS_CALL_FLAGS_NONE, 3000, NULL, NULL);
    if (!reply) return fallback;
    g_autoptr(GVariant) value = NULL;
    g_variant_get(reply, "(v)", &value);
    return g_variant_is_of_type(value, G_VARIANT_TYPE_UINT32) ? g_variant_get_uint32(value) : fallback;
}

static int open_portal(GDBusConnection *bus, gboolean cursor, char **session, guint32 *node, GError **error) {
    g_autofree char *create = new_token(), *session_token = new_token(), *select = new_token(), *start = new_token();
    GVariantBuilder options;
    g_variant_builder_init(&options, G_VARIANT_TYPE_VARDICT);
    g_variant_builder_add(&options, "{sv}", "handle_token", g_variant_new_string(create));
    g_variant_builder_add(&options, "{sv}", "session_handle_token", g_variant_new_string(session_token));
    g_autoptr(GVariant) created = request(bus, "CreateSession", create, g_variant_new("(a{sv})", &options), error);
    if (!created) return -1;
    const char *path = NULL;
    if ((!g_variant_lookup(created, "session_handle", "&s", &path) &&
         !g_variant_lookup(created, "session_handle", "&o", &path)) || !g_variant_is_object_path(path)) {
        g_set_error_literal(error, G_IO_ERROR, G_IO_ERROR_INVALID_DATA, "The desktop portal returned an invalid session.");
        return -1;
    }
    *session = g_strdup(path);
    g_variant_builder_init(&options, G_VARIANT_TYPE_VARDICT);
    g_variant_builder_add(&options, "{sv}", "handle_token", g_variant_new_string(select));
    g_variant_builder_add(&options, "{sv}", "types", g_variant_new_uint32(portal_property(bus, "AvailableSourceTypes", 1) & 3));
    g_variant_builder_add(&options, "{sv}", "multiple", g_variant_new_boolean(FALSE));
    if (cursor && (portal_property(bus, "AvailableCursorModes", 1) & 2))
        g_variant_builder_add(&options, "{sv}", "cursor_mode", g_variant_new_uint32(2));
    g_autoptr(GVariant) selected = request(bus, "SelectSources", select, g_variant_new("(oa{sv})", *session, &options), error);
    if (!selected) return -1;
    g_variant_builder_init(&options, G_VARIANT_TYPE_VARDICT);
    g_variant_builder_add(&options, "{sv}", "handle_token", g_variant_new_string(start));
    g_autoptr(GVariant) started = request(bus, "Start", start, g_variant_new("(osa{sv})", *session, "", &options), error);
    if (!started) return -1;
    g_autoptr(GVariant) streams = g_variant_lookup_value(started, "streams", G_VARIANT_TYPE("a(ua{sv})"));
    if (!streams || g_variant_n_children(streams) != 1) {
        g_set_error_literal(error, G_IO_ERROR, G_IO_ERROR_INVALID_DATA, "The desktop portal returned no single capture stream.");
        return -1;
    }
    g_autoptr(GVariant) stream = g_variant_get_child_value(streams, 0);
    g_variant_get_child(stream, 0, "u", node);
    g_variant_builder_init(&options, G_VARIANT_TYPE_VARDICT);
    g_autoptr(GUnixFDList) fds = NULL;
    g_autoptr(GVariant) reply = g_dbus_connection_call_with_unix_fd_list_sync(bus, PORTAL,
        DESKTOP, SCREENCAST, "OpenPipeWireRemote", g_variant_new("(oa{sv})", *session, &options),
        G_VARIANT_TYPE("(h)"), G_DBUS_CALL_FLAGS_NONE, 15000, NULL, &fds, NULL, error);
    if (!reply) return -1;
    if (!fds) {
        g_set_error_literal(error, G_IO_ERROR, G_IO_ERROR_INVALID_DATA, "The desktop portal returned no PipeWire descriptor.");
        return -1;
    }
    gint32 index;
    g_variant_get(reply, "(h)", &index);
    if (index < 0 || index >= g_unix_fd_list_get_length(fds)) {
        g_set_error_literal(error, G_IO_ERROR, G_IO_ERROR_INVALID_DATA, "The desktop portal returned an invalid PipeWire descriptor.");
        return -1;
    }
    return g_unix_fd_list_get(fds, index, error);
}

static gboolean transfer(GstElement *pipeline, GstAppSink *sink) {
    GstBus *bus = gst_element_get_bus(pipeline);
    gint width = 0, height = 0;
    gint64 deadline = g_get_monotonic_time() + 15 * G_TIME_SPAN_SECOND;
    gboolean success = FALSE;
    while (!stopping) {
        while (g_main_context_iteration(NULL, FALSE)) { }
        GstSample *sample = gst_app_sink_try_pull_sample(sink, 200 * GST_MSECOND);
        if (!sample) {
            GstMessage *message = gst_bus_pop_filtered(bus, GST_MESSAGE_ERROR | GST_MESSAGE_EOS);
            if (message) {
                if (GST_MESSAGE_TYPE(message) == GST_MESSAGE_ERROR) {
                    g_autoptr(GError) error = NULL;
                    gst_message_parse_error(message, &error, NULL);
                    g_printerr("%s\n", error->message);
                } else g_printerr("The desktop ended the capture stream.\n");
                gst_message_unref(message);
                break;
            }
            if (width || g_get_monotonic_time() < deadline) continue;
            g_printerr("No frames received from the desktop.\n");
            break;
        }
        GstVideoInfo info;
        GstVideoFrame frame;
        gboolean valid = gst_video_info_from_caps(&info, gst_sample_get_caps(sample)) &&
            GST_VIDEO_INFO_FORMAT(&info) == GST_VIDEO_FORMAT_BGRx &&
            GST_VIDEO_INFO_WIDTH(&info) > 0 && GST_VIDEO_INFO_HEIGHT(&info) > 0 &&
            (guint64)GST_VIDEO_INFO_WIDTH(&info) * GST_VIDEO_INFO_HEIGHT(&info) <= 33554432 &&
            gst_video_frame_map(&frame, &info, gst_sample_get_buffer(sample), GST_MAP_READ);
        gst_sample_unref(sample);
        if (!valid) {
            g_printerr("Invalid pixel format or dimensions from the desktop.\n");
            break;
        }
        gint w = GST_VIDEO_FRAME_WIDTH(&frame), h = GST_VIDEO_FRAME_HEIGHT(&frame);
        gint stride = GST_VIDEO_FRAME_PLANE_STRIDE(&frame, 0);
        const guint8 *pixels = GST_VIDEO_FRAME_PLANE_DATA(&frame, 0);
        gboolean written = stride >= w * 4;
        if (!width) {
            width = w; height = h;
            guint32 header[] = { GUINT32_TO_LE((guint32)width), GUINT32_TO_LE((guint32)height) };
            written = written && fwrite(header, sizeof header, 1, stdout) == 1;
        }
        if (w != width || h != height) {
            gst_video_frame_unmap(&frame);
            g_printerr("The capture dimensions changed. Start a new capture.\n");
            break;
        }
        for (gint y = 0; written && y < height; y++)
            written = fwrite(pixels + (gsize)y * stride, (gsize)width * 4, 1, stdout) == 1;
        gst_video_frame_unmap(&frame);
        if (!written || fflush(stdout) == EOF) { success = TRUE; break; }
    }
    gst_object_unref(bus);
    return success || stopping;
}

int main(int argc, char **argv) {
    if (argc != 4 || !(g_str_equal(argv[1], "wayland") || g_str_equal(argv[1], "x11"))) return 2;
    int fps = atoi(argv[2]);
    if (fps < 1 || fps > 240 || !(g_str_equal(argv[3], "0") || g_str_equal(argv[3], "1"))) return 2;
    gboolean wayland = g_str_equal(argv[1], "wayland"), cursor = g_str_equal(argv[3], "1");
    struct sigaction action = { .sa_handler = stop };
    sigemptyset(&action.sa_mask);
    sigaction(SIGTERM, &action, NULL);
    pid_t parent = getppid();
    if (prctl(PR_SET_PDEATHSIG, SIGTERM) == 0 && (parent == 1 || getppid() != parent)) return 0;
    signal(SIGPIPE, SIG_IGN);
    g_autoptr(GError) error = NULL;
    g_autoptr(GDBusConnection) bus = NULL;
    g_autofree char *session = NULL;
    g_autofree char *source = NULL, *description = NULL;
    int fd = -1, result = 1;
    guint closed_subscription = 0;
    guint32 node = 0;
    gst_init(NULL, NULL);
    if (wayland) {
        bus = g_bus_get_sync(G_BUS_TYPE_SESSION, NULL, &error);
        if (!bus) goto done;
        fd = open_portal(bus, cursor, &session, &node, &error);
        if (fd < 0) goto done;
        closed_subscription = g_dbus_connection_signal_subscribe(bus, PORTAL, SESSION_INTERFACE,
            "Closed", session, NULL, G_DBUS_SIGNAL_FLAGS_NONE, portal_closed, NULL, NULL);
    }
    source = wayland
        ? g_strdup_printf("pipewiresrc fd=%d path=%u", fd, node)
        : g_strdup_printf("ximagesrc use-damage=false show-pointer=%s ! video/x-raw,framerate=%d/1",
            cursor ? "true" : "false", fps);
    // PipeWire may deliver one frame for a static screen. The recorder samples the latest frame at its own rate.
    description = g_strdup_printf(
        "%s ! videoconvert ! video/x-raw,format=BGRx ! appsink name=output max-buffers=1 drop=true sync=false", source);
    GstElement *pipeline = gst_parse_launch(description, &error);
    if (pipeline) {
        GstElement *sink = gst_bin_get_by_name(GST_BIN(pipeline), "output");
        if (!error && sink && gst_element_set_state(pipeline, GST_STATE_PLAYING) != GST_STATE_CHANGE_FAILURE)
            result = transfer(pipeline, GST_APP_SINK(sink)) ? 0 : 1;
        else if (!error) g_printerr("GStreamer could not open the desktop capture source.\n");
        gst_element_set_state(pipeline, GST_STATE_NULL);
        g_clear_pointer(&sink, gst_object_unref);
        gst_object_unref(pipeline);
    }
done:
    if (error) {
        g_printerr("%s\n", error->message);
        if (g_str_equal(error->message, "Capture canceled.")) result = 3;
    }
    if (fd >= 0) close(fd);
    if (closed_subscription) g_dbus_connection_signal_unsubscribe(bus, closed_subscription);
    if (session) {
        g_autoptr(GVariant) closed = g_dbus_connection_call_sync(bus, PORTAL, session, SESSION_INTERFACE, "Close",
            NULL, NULL, G_DBUS_CALL_FLAGS_NONE, 2000, NULL, NULL);
    }
    return result;
}
