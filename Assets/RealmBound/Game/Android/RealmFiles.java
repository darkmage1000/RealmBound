package com.realmbound.files;

import android.app.Activity;
import android.app.Fragment;
import android.content.ContentResolver;
import android.content.ContentUris;
import android.content.ContentValues;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.provider.MediaStore;
import android.provider.OpenableColumns;

import com.unity3d.player.UnityPlayer;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;

/**
 * Copies of realms outside the app's own folder, so they outlive an uninstall: straight into Downloads/RealmBound (Android 10+, no
 * permission needed), or wherever the player picks (Drive included). Answers go to a Unity object as "kind|text".
 */
public final class RealmFiles {
    private static final String DIR = Environment.DIRECTORY_DOWNLOADS + "/RealmBound/";
    private static final String MIME = "application/octet-stream";

    private RealmFiles() { }

    public static boolean canSaveToDownloads() { return Build.VERSION.SDK_INT >= 29; }

    /** Names of the copies this install has put in Downloads/RealmBound, one per line. */
    public static String list(Activity activity) {
        StringBuilder sb = new StringBuilder();
        if (!canSaveToDownloads()) return "";
        try (Cursor c = query(activity)) {
            while (c != null && c.moveToNext()) sb.append(c.getString(1)).append('\n');
        } catch (RuntimeException e) { return ""; }
        return sb.toString();
    }

    private static Cursor query(Activity activity) {
        ContentResolver r = activity.getContentResolver();
        return r.query(MediaStore.Downloads.EXTERNAL_CONTENT_URI, new String[] { MediaStore.MediaColumns._ID, MediaStore.MediaColumns.DISPLAY_NAME },
            MediaStore.MediaColumns.RELATIVE_PATH + "=? AND " + MediaStore.MediaColumns.OWNER_PACKAGE_NAME + "=?", new String[] { DIR, activity.getPackageName() }, null);
    }

    /** Removes copies this install made, by name. */
    public static void drop(Activity activity, String names) {
        if (!canSaveToDownloads() || names.isEmpty()) return;
        ContentResolver r = activity.getContentResolver();
        java.util.HashSet<String> gone = new java.util.HashSet<>(java.util.Arrays.asList(names.split("\n")));
        try (Cursor c = query(activity)) {
            while (c != null && c.moveToNext())
                if (gone.contains(c.getString(1))) r.delete(ContentUris.withAppendedId(MediaStore.Downloads.EXTERNAL_CONTENT_URI, c.getLong(0)), null, null);
        } catch (RuntimeException e) { /* an old copy left behind does no harm */ }
    }

    /** Copies a file to Downloads/RealmBound. Nothing shows there until the whole file is written. */
    public static void save(final Activity activity, String src, final String name, final String kind, final String obj, final String method) {
        final FileInputStream in;
        try { in = new FileInputStream(src); }   // opened now: a later save swaps in a new file and leaves this one whole
        catch (IOException e) { UnityPlayer.UnitySendMessage(obj, method, kind + "-failed|" + e.getMessage()); return; }
        new Thread(new Runnable() { @Override public void run() {
            ContentResolver r = activity.getContentResolver(); Uri uri = null;
            try (InputStream s = in) {
                ContentValues v = new ContentValues();
                v.put(MediaStore.MediaColumns.DISPLAY_NAME, name); v.put(MediaStore.MediaColumns.MIME_TYPE, MIME);
                v.put(MediaStore.MediaColumns.RELATIVE_PATH, DIR); v.put(MediaStore.MediaColumns.IS_PENDING, 1);
                uri = r.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, v);
                if (uri == null) throw new IOException("the phone wouldn't make the file");
                long size = in.getChannel().size(), n;
                try (OutputStream out = r.openOutputStream(uri)) { n = copy(s, out); }
                if (n != size) throw new IOException("the copy came out short");
                ContentValues done = new ContentValues(); done.put(MediaStore.MediaColumns.IS_PENDING, 0);
                r.update(uri, done, null, null);
                UnityPlayer.UnitySendMessage(obj, method, kind + "|" + name);
            } catch (Exception e) {
                if (uri != null) try { r.delete(uri, null, null); } catch (RuntimeException ignored) { }
                UnityPlayer.UnitySendMessage(obj, method, kind + "-failed|" + e.getMessage());
            }
        } }, "RealmCopy").start();
    }

    private static long copy(InputStream in, OutputStream out) throws IOException {
        if (out == null) throw new IOException("the file can't be opened");
        byte[] b = new byte[65536]; long n = 0; int k;
        while ((k = in.read(b)) > 0) { out.write(b, 0, k); n += k; }
        out.flush();
        return n;
    }

    /** Lets the player choose where a copy goes. */
    public static void pickToSave(Activity activity, String src, String name, String obj, String method) { start(activity, true, src, name, obj, method); }

    /** Lets the player choose a realm file; a copy lands at dst. */
    public static void pickToOpen(Activity activity, String dst, String obj, String method) { start(activity, false, dst, "", obj, method); }

    private static void start(final Activity activity, boolean save, String path, String name, String obj, String method) {
        final Bundle b = new Bundle();
        b.putBoolean("save", save); b.putString("path", path); b.putString("name", name); b.putString("obj", obj); b.putString("method", method);
        activity.runOnUiThread(new Runnable() { @Override public void run() {
            Picker p = new Picker(); p.setArguments(b);
            activity.getFragmentManager().beginTransaction().add(p, "realm-picker").commitAllowingStateLoss();
        } });
    }

    /** An invisible helper that opens the phone's own file picker and hears back from it. */
    @SuppressWarnings("deprecation")
    public static class Picker extends Fragment {
        @Override public void onCreate(Bundle state) {
            super.onCreate(state);
            if (state != null) { close(); return; }   // the phone closed the game while the picker was open
            Bundle a = getArguments(); boolean save = a.getBoolean("save");
            Intent i = new Intent(save ? Intent.ACTION_CREATE_DOCUMENT : Intent.ACTION_OPEN_DOCUMENT);
            i.addCategory(Intent.CATEGORY_OPENABLE);
            i.setType(save ? MIME : "*/*");
            if (save) i.putExtra(Intent.EXTRA_TITLE, a.getString("name"));
            try { startActivityForResult(i, 1); }
            catch (RuntimeException e) { tell("pick-failed|this phone has no file picker"); close(); }
        }

        @Override public void onActivityResult(int request, int result, final Intent data) {
            final Bundle a = getArguments(); final Activity activity = getActivity();
            final Uri uri = result == Activity.RESULT_OK && data != null ? data.getData() : null;
            if (uri == null) { tell("pick-cancelled|"); close(); return; }
            new Thread(new Runnable() { @Override public void run() {
                ContentResolver r = activity.getContentResolver(); File f = new File(a.getString("path"));
                try {
                    if (a.getBoolean("save")) {
                        try (InputStream in = new FileInputStream(f); OutputStream out = r.openOutputStream(uri, "wt")) { copy(in, out); }
                        tell("picked-save|" + nameOf(r, uri));
                    } else {
                        try (InputStream in = r.openInputStream(uri); OutputStream out = new FileOutputStream(f)) {
                            if (in == null) throw new IOException("the file can't be read");
                            copy(in, out);
                        }
                        tell("picked-open|" + nameOf(r, uri));
                    }
                } catch (Exception e) { tell("pick-failed|" + e.getMessage()); }
            } }, "RealmPick").start();
            close();
        }

        private void tell(String m) { Bundle a = getArguments(); UnityPlayer.UnitySendMessage(a.getString("obj"), a.getString("method"), m); }
        private void close() { getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss(); }

        private static String nameOf(ContentResolver r, Uri uri) {
            try (Cursor c = r.query(uri, new String[] { OpenableColumns.DISPLAY_NAME }, null, null, null)) {
                if (c != null && c.moveToFirst() && c.getString(0) != null) return c.getString(0);
            } catch (RuntimeException ignored) { }
            return "realm";
        }
    }
}
