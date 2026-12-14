package com.benny.cookit

import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.bluetooth.BluetoothDevice
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import androidx.core.app.NotificationCompat

/** Application-level holder so the BLE link survives activity recreation. */
class CookApp : Application() {
    companion object {
        lateinit var ble: Ble
    }
    override fun onCreate() {
        super.onCreate()
        ble = Ble(this)
    }
}

/**
 * Foreground service: keeps the probe connection (and the process) alive while
 * the app is minimized, and mirrors the live temperature into a quiet,
 * ongoing notification so you can glance at it from the lock screen.
 */
class CookService : Service() {

    companion object {
        private const val NOTIF_ID = 7
        private const val CHANNEL = "cook_status"

        var instance: CookService? = null
        var connectedUp = false
        var lastStatus = "starting..."
        var lastTempTxt: String? = null
        var battTxt: String? = null

        // UI hooks - the activity registers these while it is alive
        var uiFrame: ((ByteArray) -> Unit)? = null
        var uiStatus: ((String) -> Unit)? = null
        var uiConnected: ((Boolean) -> Unit)? = null
        var uiDevices: ((List<BluetoothDevice>) -> Unit)? = null

        fun start(ctx: Context) {
            val i = Intent(ctx, CookService::class.java)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) ctx.startForegroundService(i)
            else ctx.startService(i)
        }

        fun stop(ctx: Context) {
            ctx.startService(Intent(ctx, CookService::class.java).setAction("stop"))
        }
    }

    private val main = Handler(Looper.getMainLooper())
    private var lastNotifAt = 0L
    private var pendingNotif = false

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        instance = this
        val b = CookApp.ble
        b.onFrame = { bytes -> main.post { onServiceFrame(bytes) } }
        b.onStatus = { s -> main.post {
            android.util.Log.i("CookItSvc", "status: $s")
            lastStatus = s; uiStatus?.invoke(s); refreshNotif(true) } }
        b.onConnected = { up -> main.post {
            android.util.Log.i("CookItSvc", "connected=$up")
            connectedUp = up; uiConnected?.invoke(up); refreshNotif(true) } }
        b.onDevices = { list -> main.post { uiDevices?.invoke(list) } }
        maybeAutoconnect()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == "stop") { stopSelf(); return START_NOT_STICKY }
        goForeground()
        maybeAutoconnect()
        return START_STICKY
    }

    private fun goForeground() {
        if (Build.VERSION.SDK_INT >= 26) {
            val nm = getSystemService(NotificationManager::class.java)
            if (nm.getNotificationChannel(CHANNEL) == null)
                nm.createNotificationChannel(
                    NotificationChannel(CHANNEL, "Cook status", NotificationManager.IMPORTANCE_LOW))
        }
        val n = buildNotif()
        try {
            if (Build.VERSION.SDK_INT >= 34)
                startForeground(NOTIF_ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE)
            else
                startForeground(NOTIF_ID, n)
        } catch (e: Exception) {
            android.util.Log.w("CookIt", "startForeground failed: ${e.message}")
        }
    }

    private fun buildNotif(): android.app.Notification {
        val open = PendingIntent.getActivity(this, 1,
            packageManager.getLaunchIntentForPackage(packageName),
            PendingIntent.FLAG_IMMUTABLE)
        val stopPi = PendingIntent.getService(this, 2,
            Intent(this, CookService::class.java).setAction("stop"),
            PendingIntent.FLAG_IMMUTABLE)
        return NotificationCompat.Builder(this, CHANNEL)
            .setSmallIcon(android.R.drawable.ic_menu_manage)
            .setContentTitle("CookIt Monitor")
            .setContentText(statusLine())
            .setOngoing(true)
            .setSilent(true)
            .setContentIntent(open)
            .addAction(0, "Close", stopPi)
            .build()
    }

    private fun statusLine(): String {
        val t = lastTempTxt
        val b = battTxt
        return when {
            connectedUp && t != null -> "$t" + (b?.let { " · bat $it" } ?: "")
            connectedUp -> "connected · $lastStatus"
            else -> "in background · $lastStatus"
        }
    }

    private fun refreshNotif(force: Boolean) {
        val now = System.currentTimeMillis()
        if (now - lastNotifAt < 2000) {
            // coalesce: schedule one trailing update instead of a storm
            if (!pendingNotif) {
                pendingNotif = true
                main.postDelayed({ pendingNotif = false; refreshNotif(true) }, 2100)
            }
            return
        }
        lastNotifAt = now
        try {
            getSystemService(NotificationManager::class.java).notify(NOTIF_ID, buildNotif())
        } catch (_: Exception) {}
    }

    private fun onServiceFrame(bytes: ByteArray) {
        val f = CookLogic.parse(bytes)
        if (f != null) {
            val tF = CookLogic.tempC(f.raw) * 9.0 / 5.0 + 32.0
            lastTempTxt = "%.1f".format(tF) + "°F"
            if (f.battPct > 0) battTxt = "${f.battPct.toInt()}%"
            refreshNotif(false)
        }
        uiFrame?.invoke(bytes)
    }

    private fun maybeAutoconnect() {
        if (connectedUp) return
        val saved = getSharedPreferences("cookit", Context.MODE_PRIVATE)
            .getString("last_addr", null) ?: return
        if (Build.VERSION.SDK_INT >= 31) {
            val pm = android.content.pm.PackageManager.PERMISSION_GRANTED
            val ok = checkSelfPermission(android.Manifest.permission.BLUETOOTH_CONNECT) == pm &&
                     checkSelfPermission(android.Manifest.permission.BLUETOOTH_SCAN) == pm
            if (!ok) return   // activity will connect once permissions are granted
        }
        try { CookApp.ble.connect(saved) } catch (_: Exception) {}
    }

    override fun onDestroy() {
        instance = null
        super.onDestroy()
    }
}
