package com.benny.cookit

import android.Manifest
import android.annotation.SuppressLint
import android.app.NotificationChannel
import android.app.NotificationManager
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothGatt
import android.bluetooth.BluetoothGattCallback
import android.bluetooth.BluetoothGattCharacteristic
import android.bluetooth.BluetoothGattDescriptor
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanResult
import android.bluetooth.le.ScanSettings
import android.content.Context
import android.content.Intent
import android.app.PendingIntent
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.drawIntoCanvas
import androidx.compose.ui.graphics.nativeCanvas
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.app.NotificationCompat
import androidx.core.content.FileProvider
import java.io.File
import java.text.SimpleDateFormat
import java.util.*

// ------------------------------------------------------------------ theme
object T {
    val Bg       = Color(0xFF1E1A17)   // deep smoky brown
    val Card     = Color(0xFF2B2520)
    val CardEdge = Color(0xFF40362D)
    val Text     = Color(0xFFF4EDE4)   // warm cream
    val Dim      = Color(0xFF9E8F7F)
    val Orange   = Color(0xFFF4772E)   // burnt orange
    val Red      = Color(0xFFE8404E)   // target red
    val Green    = Color(0xFF4CC98A)
    val Smoke    = Color(0xFF5E4F42)
    val Grid     = Color(0xFF383029)
}

// ------------------------------------------------------------------ cook logic
object CookLogic {
    const val CAL_A = -0.087976
    const val CAL_B = 133.465
    fun tempC(raw: Int) = CAL_A * raw + CAL_B

    data class Frame(val raw: Int, val aux: Double, val battPct: Double, val status: Int)

    fun parse(b: ByteArray): Frame? {
        // header is 0A 34 over some links, 8A 34 over others (high bit set) - mask it off
        if (b.size < 8 || (b[0].toInt() and 0x7F) != 0x0A || b[1] != 0x34.toByte()) return null
        fun u16(i: Int) = ((b[i].toInt() and 0xFF) shl 8) or (b[i + 1].toInt() and 0xFF)
        return Frame(
            u16(2),
            u16(4) / 100.0,
            (u16(6) / 25.6).coerceIn(0.0, 100.0),
            if (b.size >= 14) b[13].toInt() and 0xFF else -1
        )
    }

    data class Doneness(val label: String, val targetF: Double)
    data class Preset(val name: String, val doneness: List<Doneness>)

    val presets = listOf(
        Preset("Free cook (manual)", listOf(Doneness("manual - set target below", -1.0))),
        Preset("St. Louis-Style Ribs", listOf(
            Doneness("Tender (195F)", 195.0),
            Doneness("Fall-off-bone (203F)", 203.0),
            Doneness("Competition-style (205F)", 205.0))),
        Preset("Pork Butt / Shoulder", listOf(
            Doneness("Sliced (190F)", 190.0),
            Doneness("Pulled (200F)", 200.0),
            Doneness("Burnt Ends (205F)", 205.0))),
        Preset("Beef Brisket", listOf(
            Doneness("Sliced (195F)", 195.0),
            Doneness("Pulled (203F)", 203.0),
            Doneness("Competition (205F)", 205.0))),
        Preset("Beef Rib / Prime Rib", listOf(
            Doneness("Rare (126F)", 126.0),
            Doneness("Med-Rare (133F)", 133.0),
            Doneness("Medium (143F)", 143.0),
            Doneness("Well (152F)", 152.0))),
        Preset("Steak (Beef)", listOf(
            Doneness("Med-Rare (133F)", 133.0),
            Doneness("Medium (143F)", 143.0),
            Doneness("Med-Well (150F)", 150.0))),
        Preset("Pork Loin / Chops", listOf(
            Doneness("Medium (145F)", 145.0),
            Doneness("Well (152F)", 152.0))),
        Preset("Chicken (Whole)", listOf(
            Doneness("Breast (165F)", 165.0),
            Doneness("Thigh & Legs (175F)", 175.0))),
        Preset("Turkey", listOf(
            Doneness("Breast (165F)", 165.0),
            Doneness("Thigh (175F)", 175.0))),
        Preset("Lamb", listOf(
            Doneness("Med-Rare (138F)", 138.0),
            Doneness("Medium (145F)", 145.0))),
        Preset("Fish", listOf(
            Doneness("Flaky (130F)", 130.0),
            Doneness("Well Done (140F)", 140.0))),
        Preset("Potato / Veg", listOf(
            Doneness("Tender (190F)", 190.0),
            Doneness("Baked (205F)", 205.0))),
    )
}

// ------------------------------------------------------------------ BLE
class Ble(private val ctx: Context) {
    companion object {
        val CCCD: java.util.UUID =
            java.util.UUID.fromString("00002902-0000-1000-8000-00805F9B34FB")
    }

    var onFrame: ((ByteArray) -> Unit)? = null
    var onStatus: ((String) -> Unit)? = null
    var onConnected: ((Boolean) -> Unit)? = null
    var onDevices: ((List<BluetoothDevice>) -> Unit)? = null

    private val manager by lazy { ctx.getSystemService(Context.BLUETOOTH_SERVICE) as BluetoothManager }
    private val adapter: BluetoothAdapter? get() = manager.adapter
    private var gatt: BluetoothGatt? = null
    private var scanCb: ScanCallback? = null
    var userDisconnect = false

    // connection bookkeeping - one link at a time, no duplicate connectGatt storms
    var isConnected = false; private set
    private var connecting = false
    private var connectGen = 0
    private val watchdog = Handler(Looper.getMainLooper())
    private var watchdogRun: Runnable? = null

    private fun clearWatchdog() {
        watchdogRun?.let { watchdog.removeCallbacks(it) }
        watchdogRun = null
    }

    val scanner get() = adapter?.bluetoothLeScanner

    @SuppressLint("MissingPermission")
    fun startScan() {
        val found = LinkedHashMap<String, BluetoothDevice>()
        onDevices?.invoke(emptyList())
        val seenOther = LinkedHashMap<String, String>()
        val cb = object : ScanCallback() {
            override fun onScanResult(callbackType: Int, r: ScanResult) {
                val d = r.device
                val name = r.scanRecord?.deviceName ?: d.name ?: return
                if (name.contains("MW2", ignoreCase = true)) {
                    if (!found.containsKey(d.address)) {
                        found[d.address] = d
                        onDevices?.invoke(found.values.toList())
                        onStatus?.invoke("probe found: $name (${d.address})")
                    }
                } else if (!seenOther.containsKey(d.address)) {
                    seenOther[d.address] = name
                    onStatus?.invoke("ble: $name (${d.address})")
                }
            }
        }
        scanCb = cb
        try {
            scanner?.startScan(null,
                ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build(), cb)
        } catch (_: SecurityException) { onStatus?.invoke("Bluetooth permission missing") }
        // auto-stop after 12 s like the desktop app
        Handler(Looper.getMainLooper()).postDelayed({ stopScan() }, 12_000)
    }

    @SuppressLint("MissingPermission")
    fun stopScan() { try { scanCb?.let { scanner?.stopScan(it) } } catch (_: Exception) {} }

    @SuppressLint("MissingPermission")
    fun connect(addr: String) {
        if (isConnected) { onStatus?.invoke("already connected"); return }
        if (connecting) { onStatus?.invoke("connect already in progress"); return }
        userDisconnect = false
        stopScan()
        val d = adapter?.getRemoteDevice(addr)
        if (d == null) { onStatus?.invoke("device not found (out of range?)"); return }
        connecting = true
        val gen = ++connectGen
        onStatus?.invoke("Connecting...")
        // close any stale gatt from a previous attempt
        try { gatt?.close() } catch (_: Exception) {}
        gatt = d.connectGatt(ctx, false, object : BluetoothGattCallback() {
            override fun onConnectionStateChange(g: BluetoothGatt, status: Int, newState: Int) {
                if (gen != connectGen || g !== gatt) return   // stale callback from an old attempt
                when (newState) {
                    BluetoothProfile.STATE_CONNECTED -> {
                        clearWatchdog()
                        onStatus?.invoke("Connected - discovering...")
                        try { g.discoverServices() }
                        catch (e: Exception) { onStatus?.invoke("discover failed: ${e.message}") }
                    }
                    BluetoothProfile.STATE_DISCONNECTED -> {
                        clearWatchdog()
                        connecting = false
                        isConnected = false
                        onConnected?.invoke(false)
                        onStatus?.invoke("Disconnected")
                        try { g.close() } catch (_: Exception) {}
                    }
                }
            }
            override fun onServicesDiscovered(g: BluetoothGatt, status: Int) {
                if (gen != connectGen || g !== gatt) return
                if (status != BluetoothGatt.GATT_SUCCESS) {
                    connecting = false
                    onStatus?.invoke("GATT discovery failed ($status)"); return
                }
                var n = 0
                for (s in g.services) for (c in s.characteristics) {
                    val p = c.properties
                    val notify = p and BluetoothGattCharacteristic.PROPERTY_NOTIFY != 0 ||
                                 p and BluetoothGattCharacteristic.PROPERTY_INDICATE != 0
                    android.util.Log.d("CookIt", "char ${c.uuid} props=$p notify=$notify")
                    if (!notify) continue
                    try {
                        g.setCharacteristicNotification(c, true)
                        c.getDescriptor(CCCD)?.let {
                            val ok = g.writeDescriptor(it, BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE)
                            android.util.Log.d("CookIt", "writeDescriptor ${c.uuid} queued=$ok")
                        } ?: android.util.Log.w("CookIt", "no CCCD on ${c.uuid}")
                        n++
                    } catch (e: Exception) {
                        android.util.Log.w("CookIt", "subscribe failed ${c.uuid}: ${e.message}")
                    }
                }
                connecting = false
                isConnected = n > 0
                onStatus?.invoke(if (n > 0) "Connected ($n channel(s))" else "Connected but no notify channels")
                onConnected?.invoke(true)
            }
            override fun onCharacteristicChanged(g: BluetoothGatt, c: BluetoothGattCharacteristic, v: ByteArray) {
                if (gen != connectGen || g !== gatt) return
                onFrame?.invoke(v)
            }
            @Suppress("DEPRECATION")
            override fun onCharacteristicChanged(g: BluetoothGatt, c: BluetoothGattCharacteristic) {
                if (gen != connectGen || g !== gatt) return
                onFrame?.invoke(c.value)
            }
            override fun onDescriptorWrite(g: BluetoothGatt, d: BluetoothGattDescriptor, status: Int) {
                android.util.Log.d("CookIt", "onDescriptorWrite ${d.characteristic.uuid} status=$status")
            }
        }, BluetoothDevice.TRANSPORT_LE)
        // if nothing happens within 20 s, reset so the user/reconnect logic can retry
        val w = Runnable {
            if (gen == connectGen && !isConnected) {
                connecting = false
                onStatus?.invoke("connect timed out - will retry")
                try { gatt?.close() } catch (_: Exception) {}
                gatt = null
            }
        }
        watchdogRun = w
        watchdog.postDelayed(w, 20_000)
    }

    fun disconnect() {
        userDisconnect = true
        connectGen++          // invalidate all pending callbacks
        clearWatchdog()
        connecting = false
        isConnected = false
        try { gatt?.disconnect() } catch (_: Exception) {}
        try { gatt?.close() } catch (_: Exception) {}
        gatt = null
    }
}

// ------------------------------------------------------------------ activity
class MainActivity : ComponentActivity() {

    private val ble get() = CookApp.ble
    private val handler = Handler(Looper.getMainLooper())
    private val prefs by lazy { getSharedPreferences("cookit", Context.MODE_PRIVATE) }

    // shared UI state
    val points = mutableStateListOf<Pair<Long, Double>>()   // epoch ms -> F
    val logLines = mutableStateListOf<String>()
    val csvRows = mutableListOf<String>()
    val ramp = ArrayDeque<Pair<Long, Double>>()             // 10-min ramp window (ms, F)

    var useF by mutableStateOf(true)
    var statusText by mutableStateOf("Starting...")
    var connected by mutableStateOf(false)
    var tempF by mutableStateOf<Double?>(null)
    var rawVal by mutableStateOf<Int?>(null)
    var battPct by mutableStateOf<Double?>(null)
    var devices by mutableStateOf<List<BluetoothDevice>>(emptyList())
    var selAddr by mutableStateOf<String?>(null)
    var minT by mutableStateOf<Double?>(null)
    var maxT by mutableStateOf<Double?>(null)
    var sumT by mutableStateOf(0.0)
    var cntT by mutableStateOf(0)
    var meatIdx by mutableStateOf(1)
    var doneIdx by mutableStateOf(1)
    var alarmOn by mutableStateOf(true)
    var alarmFired by mutableStateOf(false)
    var targetReachedAt by mutableStateOf<Long?>(null)
    var windowMin by mutableStateOf(5)
    var ledOn by mutableStateOf(false)
    var lastFrameAt by mutableStateOf(0L)

    private var reconnectAttempts = 0

    private val permLauncher = registerForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions()) { go() }

    @SuppressLint("MissingPermission")
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (intent.getBooleanExtra("dismiss_alarm", false)) handler.post { stopAlarm() }

        window.statusBarColor = android.graphics.Color.parseColor("#1E1A17")
        window.navigationBarColor = android.graphics.Color.parseColor("#1E1A17")

        if (Build.VERSION.SDK_INT >= 26) {
            val ch = NotificationChannel("cook_alarm", "Cook alarms",
                NotificationManager.IMPORTANCE_HIGH)
            getSystemService(NotificationManager::class.java).createNotificationChannel(ch)
        }

        CookService.start(this)
        CookService.uiFrame = { bytes -> handler.post { onFrame(bytes) } }
        CookService.uiStatus = { s -> handler.post { statusText = s; log(s) } }
        CookService.uiDevices = { list -> handler.post { devices = list } }
        CookService.uiConnected = { up -> handler.post { onConnected(up) } }

        setContent { CookItTheme { MainUi(this) } }
        requestPerms()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        if (intent.getBooleanExtra("dismiss_alarm", false)) handler.post { stopAlarm() }
    }

    private fun requestPerms() {
        val wanted = mutableListOf<String>()
        if (Build.VERSION.SDK_INT >= 31) {
            wanted += Manifest.permission.BLUETOOTH_SCAN
            wanted += Manifest.permission.BLUETOOTH_CONNECT
        } else {
            wanted += Manifest.permission.ACCESS_FINE_LOCATION
        }
        if (Build.VERSION.SDK_INT >= 33) wanted += Manifest.permission.POST_NOTIFICATIONS
        val missing = wanted.filter {
            checkSelfPermission(it) != android.content.pm.PackageManager.PERMISSION_GRANTED
        }
        if (missing.isEmpty()) go() else permLauncher.launch(missing.toTypedArray())
    }

    @SuppressLint("MissingPermission")
    private fun go() {
        val saved = prefs.getString("last_addr", null)
        if (saved != null) { log("auto-connecting to saved probe..."); ble.connect(saved) }
        else { log("scanning for MW2 probe..."); ble.startScan() }
    }

    private fun onConnected(up: Boolean) {
        connected = up
        if (up) {
            reconnectAttempts = 0
            selAddr?.let { prefs.edit().putString("last_addr", it).apply() }
        } else if (!ble.userDisconnect) {
            scheduleReconnect()
        }
    }

    private fun scheduleReconnect() {
        if (reconnectAttempts >= 8) { log("gave up reconnecting - tap Connect to retry"); return }
        reconnectAttempts++
        val delayMs = if (reconnectAttempts == 1) 4000L else 12000L
        handler.postDelayed({
            log("reconnect attempt $reconnectAttempts in ${delayMs / 1000}s")
            val addr = prefs.getString("last_addr", null) ?: return@postDelayed
            selAddr = addr
            ble.connect(addr)
        }, delayMs)
    }

    private fun onFrame(bytes: ByteArray) {
        android.util.Log.d("CookIt", "frame ${bytes.size}B: " +
            bytes.joinToString(" ") { "%02X".format(it) })
        if (bytes.size >= 8 && bytes[0] == 0x0A.toByte() && bytes[1] != 0x34.toByte())
            log("frame header ${"%02X %02X".format(bytes[0], bytes[1])} - parsing anyway")
        val f = CookLogic.parse(bytes) ?: run {
            log("unparsed frame (${bytes.size}B)")
            return
        }
        val tC = CookLogic.tempC(f.raw)
        val tF = tC * 9.0 / 5.0 + 32.0
        val now = System.currentTimeMillis()

        rawVal = f.raw
        battPct = f.battPct
        tempF = tF
        lastFrameAt = now

        points.add(now to tF)
        if (points.size > 20000) points.removeAt(0)
        minT = if (minT == null) tF else minOf(minT!!, tF)
        maxT = if (maxT == null) tF else maxOf(maxT!!, tF)
        sumT += tF; cntT++

        ramp.addLast(now to tF)
        while (ramp.size > 2 && ramp.first().first < now - 600_000L) ramp.removeFirst()

        val ts = SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US).format(Date(now))
        csvRows.add("$ts,${f.raw},${"%.1f".format(f.battPct)},${"%.2f".format(f.aux)},${f.status},${"%.2f".format(tC)},${"%.2f".format(tF)}")

        val tgt = targetF()
        if (tgt > 0 && tF >= tgt && targetReachedAt == null) {
            targetReachedAt = now
            log("target ${tgt.toInt()}F reached")
        }
        if (alarmOn && tgt > 0 && !alarmFired && tF >= tgt) fireAlarm(tgt)
    }

    fun targetF(): Double {
        val p = CookLogic.presets.getOrNull(meatIdx) ?: return -1.0
        val d = p.doneness.getOrNull(doneIdx) ?: return -1.0
        return d.targetF
    }

    @SuppressLint("MissingPermission")
    private fun fireAlarm(tgt: Double) {
        alarmFired = true
        log("*** TARGET ${tgt.toInt()}F REACHED ***")
        Toast.makeText(this, "Target ${tgt.toInt()}F reached - pull it!", Toast.LENGTH_LONG).show()
        try {
            val v = getSystemService(Context.VIBRATOR_SERVICE) as Vibrator
            v.vibrate(VibrationEffect.createWaveform(longArrayOf(0, 600, 250, 600), 0))
        } catch (_: Exception) {}
        try {
            val open = PendingIntent.getActivity(this, 101,
                Intent(this, MainActivity::class.java)
                    .putExtra("dismiss_alarm", true)
                    .addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
            val n = NotificationCompat.Builder(this, "cook_alarm")
                .setSmallIcon(android.R.drawable.ic_lock_idle_alarm)
                .setContentTitle("Target reached!")
                .setContentText("Pull the meat at ${tgt.toInt()}F")
                .setPriority(NotificationManager.IMPORTANCE_HIGH)
                .setAutoCancel(true)
                .setContentIntent(open)
                .addAction(0, "Dismiss", open)
                .build()
            getSystemService(NotificationManager::class.java).notify(1, n)
        } catch (_: Exception) {}
    }

    fun stopAlarm() {
        alarmFired = false
        ledOn = false
        alarmOn = false
        log("--- alarm dismissed (alarm turned off) ---")
        cancelAlarmHardware()
    }

    private fun cancelAlarmHardware() {
        try {
            (getSystemService(Context.VIBRATOR_SERVICE) as Vibrator).cancel()
        } catch (_: Exception) {}
        try {
            getSystemService(NotificationManager::class.java).cancel(1)
        } catch (_: Exception) {}
    }

    fun log(s: String) {
        val ts = SimpleDateFormat("HH:mm:ss", Locale.US).format(Date())
        logLines.add(0, "[$ts] $s")
        while (logLines.size > 200) logLines.removeAt(logLines.size - 1)
    }

    fun exportCsv() {
        try {
            val f = File(cacheDir,
                "cookit_log_${SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date())}.csv")
            f.writeText("time,raw,batt_pct,aux,status,temp_c,temp_f\n" + csvRows.joinToString("\n"))
            val uri = FileProvider.getUriForFile(this, "com.benny.cookit.fileprovider", f)
            val i = Intent(Intent.ACTION_SEND).apply {
                type = "text/csv"
                putExtra(Intent.EXTRA_STREAM, uri)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            startActivity(Intent.createChooser(i, "Share cook log"))
        } catch (e: Exception) {
            Toast.makeText(this, "Export failed: ${e.message}", Toast.LENGTH_SHORT).show()
        }
    }

    fun scan() { log("scanning..."); ble.startScan() }
    fun connectSelected() {
        val addr = selAddr ?: devices.firstOrNull()?.address
        if (addr == null) { log("no device selected"); return }
        prefs.edit().putString("last_addr", addr).apply()
        ble.connect(addr)
    }
    fun disconnect() { ble.disconnect() }
    fun disarm() {
        alarmFired = false
        ledOn = false
        cancelAlarmHardware()
        log("alarm switched off - dismissed")
    }
}

// ------------------------------------------------------------------ UI
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CookItTheme(content: @Composable () -> Unit) {
    val scheme = darkColorScheme(
        primary = T.Orange, onPrimary = T.Bg,
        secondary = T.Orange, onSecondary = T.Bg,
        background = T.Bg, onBackground = T.Text,
        surface = T.Card, onSurface = T.Text,
        surfaceVariant = T.Card, onSurfaceVariant = T.Dim,
        error = T.Red, onError = T.Text,
        outline = T.CardEdge
    )
    MaterialTheme(colorScheme = scheme, content = content)
}

@Composable
fun SectionCard(title: String, content: @Composable ColumnScope.() -> Unit) {
    Column(
        Modifier.fillMaxWidth()
            .background(T.Card, RoundedCornerShape(18.dp))
            .border(1.dp, T.CardEdge, RoundedCornerShape(18.dp))
            .padding(14.dp)
    ) {
        if (title.isNotEmpty()) {
            Text(title.uppercase(), color = T.Dim, fontSize = 10.5.sp,
                fontWeight = FontWeight.Bold, letterSpacing = 1.4.sp)
            Spacer(Modifier.height(8.dp))
        }
        content()
    }
}

@Composable
fun Chip(text: String, selected: Boolean, onClick: () -> Unit) {
    Box(
        Modifier
            .clip(RoundedCornerShape(50))
            .background(if (selected) T.Orange else T.Bg)
            .border(1.dp, if (selected) T.Orange else T.CardEdge, RoundedCornerShape(50))
            .clickable(onClick = onClick)
            .padding(horizontal = 13.dp, vertical = 6.dp)
    ) {
        Text(text, fontSize = 12.sp,
            color = if (selected) T.Bg else T.Dim, fontWeight = FontWeight.SemiBold)
    }
}

@Composable
fun MainUi(a: MainActivity) {
    Column(
        Modifier.fillMaxSize()
            .background(T.Bg)
            .verticalScroll(rememberScrollState())
            .padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        // ---- top bar
        Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text("CookIt Monitor", color = T.Text, fontSize = 20.sp, fontWeight = FontWeight.Bold)
                Text(a.statusText, color = T.Dim, fontSize = 12.sp)
            }
            Box(Modifier.size(12.dp).clip(RoundedCornerShape(6.dp))
                .background(if (a.connected) T.Green else T.Red))
            Spacer(Modifier.width(10.dp))
            Chip("°F", a.useF) { a.useF = !a.useF }
        }

        HeroCard(a)
        ChartCard(a)
        CookPlanCard(a)
        ConnectionCard(a)
        LogCard(a)
        Spacer(Modifier.height(6.dp))
    }
}

fun disp(tF: Double, useF: Boolean) = if (useF) tF else (tF - 32) * 5 / 9
fun unit(useF: Boolean) = if (useF) "F" else "C"

@Composable
fun HeroCard(a: MainActivity) {
    SectionCard("") {
        val tf = a.tempF
        Row(verticalAlignment = Alignment.Bottom, horizontalArrangement = Arrangement.Center,
            modifier = Modifier.fillMaxWidth()) {
            Text(
                tf?.let { "${"%.1f".format(disp(it, a.useF))}" } ?: "--",
                color = T.Text, fontSize = 64.sp, fontWeight = FontWeight.Black,
                lineHeight = 66.sp
            )
            Spacer(Modifier.width(6.dp))
            Text(if (tf != null) unit(a.useF) else "", color = T.Orange,
                fontSize = 22.sp, fontWeight = FontWeight.Bold,
                modifier = Modifier.padding(bottom = 10.dp))
        }
        Row(horizontalArrangement = Arrangement.Center, modifier = Modifier.fillMaxWidth()) {
            Text(
                "raw ${a.rawVal?.toString()?.padStart(5) ?: "-----"}" +
                    "   bat ${a.battPct?.let { "${it.toInt()}" } ?: "--"}%" +
                    if (a.lastFrameAt > 0) "   " + SimpleDateFormat("HH:mm:ss", Locale.US)
                        .format(Date(a.lastFrameAt)) else "",
                color = T.Dim, fontSize = 12.sp,
                fontFamily = androidx.compose.ui.text.font.FontFamily.Monospace
            )
        }
        Spacer(Modifier.height(10.dp))
        Row(Modifier.fillMaxWidth()) {
            Stat("MIN", a.minT?.let { "${"%.0f".format(disp(it, a.useF))}°" } ?: "—")
            Stat("MAX", a.maxT?.let { "${"%.0f".format(disp(it, a.useF))}°" } ?: "—")
            Stat("AVG", if (a.cntT > 0) "${"%.0f".format(disp(a.sumT / a.cntT, a.useF))}°" else "—")
            Stat("READINGS", a.cntT.toString(), Modifier.weight(1f))
        }
    }
}

@Composable
fun Stat(label: String, value: String, mod: Modifier = Modifier) {
    Column(mod) {
        Text(label, color = T.Dim, fontSize = 9.5.sp, fontWeight = FontWeight.Bold,
            letterSpacing = 0.8.sp)
        Text(value, color = T.Text, fontSize = 14.sp, fontWeight = FontWeight.Bold)
    }
}

@Composable
fun ChartCard(a: MainActivity) {
    SectionCard("Temperature - live") {
        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            Chip("5 min", a.windowMin == 5) { a.windowMin = 5 }
            Chip("30 min", a.windowMin == 30) { a.windowMin = 30 }
            Chip("2 h", a.windowMin == 120) { a.windowMin = 120 }
            Chip("All", a.windowMin == 0) { a.windowMin = 0 }
            Spacer(Modifier.weight(1f))
            val tf = a.tempF
            if (tf != null) Text(
                "${"%.1f".format(disp(tf, a.useF))}°",
                color = T.Orange, fontSize = 16.sp, fontWeight = FontWeight.Bold)
        }
        Spacer(Modifier.height(8.dp))
        TempChart(
            points = a.points.toList(),
            targetF = if (a.alarmOn) a.targetF() else -1.0,
            windowMin = a.windowMin,
            useF = a.useF,
            modifier = Modifier.fillMaxWidth().height(210.dp)
        )
    }
}

@Composable
fun TempChart(
    points: List<Pair<Long, Double>>,
    targetF: Double,
    windowMin: Int,
    useF: Boolean,
    modifier: Modifier = Modifier
) {
    Canvas(modifier) {
        val w = size.width; val h = size.height
        val mL = 30f; val mR = 8f; val mT = 10f; val mB = 16f
        val l = mL; val t = mT; val r = w - mR; val b = h - mB
        val pw = r - l; val ph = b - t

        val paintDim = android.graphics.Paint().apply {
            color = android.graphics.Color.parseColor("#9E8F7F")
            textSize = 20f; isAntiAlias = true; textAlign = android.graphics.Paint.Align.RIGHT
        }
        val paintRed = android.graphics.Paint().apply {
            color = android.graphics.Color.parseColor("#E8404E")
            textSize = 21f; isAntiAlias = true; isFakeBoldText = true
        }

        if (points.size < 2) {
            drawIntoCanvas { c ->
                c.nativeCanvas.drawText("waiting for probe...", l + 8f, t + ph / 2,
                    android.graphics.Paint().apply {
                        color = android.graphics.Color.parseColor("#9E8F7F"); textSize = 24f })
            }
            return@Canvas
        }

        fun df(v: Double) = if (useF) v else (v - 32) * 5 / 9

        val t1 = points.last().first
        val t0 = if (windowMin == 0) points.first().first
                 else t1 - windowMin * 60_000L
        val visible = points.filter { it.first >= t0 }
        if (visible.size < 2) return@Canvas

        var lo = df(visible.minOf { it.second })
        var hi = df(visible.maxOf { it.second })
        val tgt = if (targetF > 0) df(targetF) else null
        if (tgt != null) { lo = minOf(lo, tgt); hi = maxOf(hi, tgt) }
        val pad = maxOf(2.0, (hi - lo) * 0.15)
        lo -= pad; hi += pad

        // grid + y labels
        val gridPaint = android.graphics.Paint().apply {
            color = android.graphics.Color.parseColor("#383029"); strokeWidth = 1f }
        val yStep = if (useF) 10.0 else 5.0
        var v = kotlin.math.ceil(lo / yStep) * yStep
        drawIntoCanvas { c ->
            while (v <= hi) {
                val y = (b - ((v - lo) / (hi - lo) * ph)).toFloat()
                c.nativeCanvas.drawLine(l, y, r, y, gridPaint)
                c.nativeCanvas.drawText(v.toInt().toString(), l - 4f, y + 6f, paintDim)
                v += yStep
            }
        }

        fun px(p: Pair<Long, Double>): Float =
            l + ((p.first - t0).toFloat() / (t1 - t0).toFloat() * pw)
        fun py(p: Pair<Long, Double>): Float =
            b - ((df(p.second) - lo).toFloat() / (hi - lo).toFloat() * ph)

        // area fill + line
        val stride = maxOf(1, visible.size / maxOf(60, (pw / 2).toInt()))
        val line = Path()
        for (i in visible.indices step stride) {
            val p = visible[i]
            if (i == 0) line.moveTo(px(p), py(p)) else line.lineTo(px(p), py(p))
        }
        val lastP = visible.last()
        line.lineTo(px(lastP), b); line.lineTo(px(visible.first()), b); line.close()

        drawPath(
            path = line,
            brush = Brush.verticalGradient(
                colors = listOf(T.Orange.copy(alpha = 0.30f), T.Orange.copy(alpha = 0.02f)),
                startY = t, endY = b
            )
        )
        val strokePath = Path()
        for (i in visible.indices step stride) {
            val p = visible[i]
            if (i == 0) strokePath.moveTo(px(p), py(p)) else strokePath.lineTo(px(p), py(p))
        }
        drawPath(strokePath, T.Orange, style = Stroke(width = 4f))

        // target line
        if (tgt != null && tgt >= lo && tgt <= hi) {
            val y = (b - ((tgt - lo) / (hi - lo) * ph)).toFloat()
            drawLine(
                color = T.Red,
                start = Offset(l, y), end = Offset(r, y),
                strokeWidth = 3f,
                pathEffect = PathEffect.dashPathEffect(floatArrayOf(14f, 9f))
            )
            drawIntoCanvas { c ->
                c.nativeCanvas.drawText("remove at ${tgt.toInt()}°", l + 8f, y - 7f, paintRed)
            }
        }

        // live dot
        drawCircle(T.Orange, 7f, Offset(px(lastP), py(lastP)))
        drawCircle(T.Bg, 3.5f, Offset(px(lastP), py(lastP)))
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun CookPlanCard(a: MainActivity) {
    val preset = CookLogic.presets[a.meatIdx]
    SectionCard("Cook plan") {
        var meatExp by remember { mutableStateOf(false) }
        ExposedDropdownMenuBox(expanded = meatExp, onExpandedChange = { meatExp = it }) {
            OutlinedTextField(
                value = preset.name, onValueChange = {}, readOnly = true,
                label = { Text("Meat") },
                trailingIcon = { ExposedDropdownMenuDefaults.TrailingIcon(expanded = meatExp) },
                colors = cookFieldColors(),
                modifier = Modifier.menuAnchor().fillMaxWidth()
            )
            ExposedDropdownMenu(expanded = meatExp, onDismissRequest = { meatExp = false }) {
                CookLogic.presets.forEachIndexed { i, p ->
                    DropdownMenuItem(
                        text = { Text(p.name, color = T.Text) },
                        onClick = {
                            a.meatIdx = i
                            a.doneIdx = if (p.doneness.size > 1) 1 else 0
                            a.alarmFired = false
                            a.targetReachedAt = null
                            meatExp = false
                        })
                }
            }
        }
        Spacer(Modifier.height(8.dp))
        var doneExp by remember { mutableStateOf(false) }
        ExposedDropdownMenuBox(expanded = doneExp, onExpandedChange = { doneExp = it }) {
            OutlinedTextField(
                value = preset.doneness.getOrNull(a.doneIdx)?.label ?: "manual",
                onValueChange = {}, readOnly = true,
                label = { Text("Desired finish") },
                trailingIcon = { ExposedDropdownMenuDefaults.TrailingIcon(expanded = doneExp) },
                colors = cookFieldColors(),
                modifier = Modifier.menuAnchor().fillMaxWidth()
            )
            ExposedDropdownMenu(expanded = doneExp, onDismissRequest = { doneExp = false }) {
                preset.doneness.forEachIndexed { i, d ->
                    DropdownMenuItem(
                        text = { Text(d.label, color = T.Text) },
                        onClick = {
                            a.doneIdx = i; doneExp = false
                            if (d.targetF > 0) {
                                a.alarmOn = true; a.alarmFired = false; a.targetReachedAt = null
                                a.log("cook plan: ${preset.name} - ${d.label}")
                            }
                        })
                }
            }
        }
        Spacer(Modifier.height(10.dp))
        val tgt = a.targetF()
        Text(
            if (tgt > 0) "Remove at ${disp(tgt, a.useF).toInt()}°${unit(a.useF)}"
            else "Free cook - manual target",
            color = T.Red, fontSize = 17.sp, fontWeight = FontWeight.Bold)
        Spacer(Modifier.height(3.dp))
        val eta = estLines(a)
        Text(eta[0], color = if (a.alarmFired) T.Red else T.Orange,
            fontSize = 15.sp, fontWeight = FontWeight.SemiBold)
        if (eta.size > 1 && eta[1].isNotEmpty())
            Text(eta[1], color = T.Dim, fontSize = 12.sp)
        Spacer(Modifier.height(4.dp))
        Row(verticalAlignment = Alignment.CenterVertically) {
            Switch(checked = a.alarmOn, onCheckedChange = {
                a.alarmOn = it
                if (!it) a.disarm()
                else { a.targetReachedAt = null; a.log("alarm armed at ${a.targetF().toInt()}F") }
            })
            Text("alarm", color = T.Text, fontSize = 13.sp)
            Spacer(Modifier.weight(1f))
            Box(Modifier.size(14.dp)
                .clip(RoundedCornerShape(7.dp))
                .background(if (a.alarmFired && a.ledOn) T.Red else T.CardEdge))
            Spacer(Modifier.width(8.dp))
            Text(if (a.alarmFired) "REACHED" else if (a.alarmOn) "armed" else "off",
                color = T.Dim, fontSize = 11.sp)
        }
        if (a.alarmFired) {
            Spacer(Modifier.height(12.dp))
            Button(
                onClick = { a.stopAlarm() },
                colors = ButtonDefaults.buttonColors(containerColor = T.Red),
                modifier = Modifier.fillMaxWidth().height(52.dp))
            {
                Text("STOP ALARM", color = Color.White, fontWeight = FontWeight.Bold, fontSize = 16.sp)
            }
        }
    }
    LaunchedEffect(a.alarmFired) {
        while (a.alarmFired) { a.ledOn = !a.ledOn; kotlinx.coroutines.delay(400) }
    }
}

/** Least-squares ramp rate (°F per minute) over readings within the last
 *  windowMs (Long.MAX_VALUE = whole recorded history). Null if not enough data. */
fun slopeOver(points: List<Pair<Long, Double>>, nowMs: Long, windowMs: Long): Double? {
    val win = if (windowMs == Long.MAX_VALUE) points
              else points.filter { it.first >= nowMs - windowMs }
    if (win.size < 4) return null
    if ((win.last().first - win.first().first) < 120_000L) return null
    val t0 = win.first().first
    var sx = 0.0; var sy = 0.0; var sxx = 0.0; var sxy = 0.0
    for ((t, y) in win) {
        val x = (t - t0) / 60000.0
        sx += x; sy += y; sxx += x * x; sxy += x * y
    }
    val n = win.size
    val den = n * sxx - sx * sx
    if (kotlin.math.abs(den) < 1e-9) return null
    return (n * sxy - sx * sy) / den
}

/** Two lines: [0] headline (ETA / stall / done), [1] detail (ramp + window). */
fun estLines(a: MainActivity): List<String> {
    val tgt = a.targetF()
    if (tgt <= 0) return listOf("free cook - pick a finish for an estimate")
    val tf = a.tempF ?: return listOf("waiting for readings...")
    val now = System.currentTimeMillis()
    val u = unit(a.useF)
    if (tf >= tgt && a.alarmOn) {
        val at = a.targetReachedAt
        return if (at != null)
            listOf("DONE - pull it now (hit ${tgt.toInt()}°$u at " +
                SimpleDateFormat("HH:mm", Locale.US).format(Date(at)) + ")")
        else listOf("DONE - pull it now")
    }
    val pts = a.points
    val s15 = slopeOver(pts, now, 15 * 60_000L)
    val s60 = slopeOver(pts, now, 60 * 60_000L)
    val sFull = slopeOver(pts, now, Long.MAX_VALUE)
    val s5 = slopeOver(pts, now, 5 * 60_000L)
    fun fmtS(s: Double) = String.format(Locale.US, "%+.1f", s)
    // Prefer the freshest meaningful window; fall back to older ones if stalled
    val chosen: Pair<Double, String>? = when {
        s15 != null && s15 >= 0.1 -> s15 to "last 15 min"
        s5 != null && s5 >= 0.1 -> s5 to "last 5 min"
        s60 != null && s60 >= 0.1 -> s60 to "last hour"
        sFull != null && sFull >= 0.1 -> sFull to "whole cook"
        else -> null
    }
    if (chosen == null) {
        val any = s15 ?: s5 ?: s60 ?: sFull
        return if (any != null)
            listOf("stalled - no rise lately",
                "holding at " + "%.1f".format(tf) + u +
                " · target " + tgt.toInt() + u + " · ramp " + fmtS(any) + "/min")
        else listOf("Est. - watching...",
            "need a couple of minutes of readings first")
    }
    val (slope, winLabel) = chosen
    val mins = (tgt - tf) / slope
    val clock = SimpleDateFormat("HH:mm", Locale.US)
        .format(Date(now + (mins * 60000).toLong()))
    val minsTxt = when {
        mins < 1 -> "<1"
        mins > 999 -> "999+"
        else -> kotlin.math.round(mins).toInt().toString()
    }
    val stalledNote = if (s15 != null && s15 < 0.1 && winLabel != "last 5 min")
        " · stalled lately" else ""
    return listOf(
        "ETA $clock · in ~$minsTxt min",
        "ramp " + fmtS(slope) + "°$u/min ($winLabel)$stalledNote")
}

@Composable
fun cookFieldColors() = OutlinedTextFieldDefaults.colors(
    focusedTextColor = T.Text, unfocusedTextColor = T.Text,
    focusedBorderColor = T.Orange, unfocusedBorderColor = T.CardEdge,
    focusedLabelColor = T.Orange, unfocusedLabelColor = T.Dim,
    cursorColor = T.Orange,
    focusedContainerColor = T.Bg, unfocusedContainerColor = T.Bg
)

val Monospace = androidx.compose.ui.text.font.FontFamily.Monospace

@Composable
fun OrangeButton(text: String, enabled: Boolean = true, mod: Modifier = Modifier, onClick: () -> Unit) {
    Button(onClick = onClick, enabled = enabled,
        colors = ButtonDefaults.buttonColors(
            containerColor = T.Orange, contentColor = T.Bg,
            disabledContainerColor = T.CardEdge, disabledContentColor = T.Dim),
        shape = RoundedCornerShape(50),
        contentPadding = PaddingValues(horizontal = 14.dp, vertical = 8.dp),
        modifier = mod.height(38.dp)) {
        Text(text, fontSize = 12.5.sp, fontWeight = FontWeight.Bold)
    }
}

@Composable
fun ConnectionCard(a: MainActivity) {
    SectionCard("Connection") {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(10.dp).clip(RoundedCornerShape(5.dp))
                .background(if (a.connected) T.Green else T.Red))
            Spacer(Modifier.width(8.dp))
            Text(a.statusText, color = T.Text, fontSize = 13.sp)
        }
        Spacer(Modifier.height(6.dp))
        if (a.devices.isEmpty()) {
            Text("no probes found yet - tap Scan", color = T.Dim, fontSize = 12.sp)
        } else {
            LazyColumn(Modifier.heightIn(max = 96.dp)) {
                items(a.devices, key = { it.address }) { d ->
                    Row(
                        Modifier.fillMaxWidth()
                            .clip(RoundedCornerShape(8.dp))
                            .clickable { a.selAddr = d.address }
                            .background(if (a.selAddr == d.address) T.CardEdge else Color.Transparent)
                            .padding(horizontal = 8.dp, vertical = 7.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Column(Modifier.weight(1f)) {
                            Text(d.name ?: "MW2 probe", color = T.Text,
                                fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                            Text(d.address, color = T.Dim, fontSize = 11.sp, fontFamily = Monospace)
                        }
                        if (a.selAddr == d.address)
                            Box(Modifier.size(10.dp).clip(RoundedCornerShape(5.dp)).background(T.Orange))
                    }
                }
            }
        }
        Spacer(Modifier.height(8.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OrangeButton("Scan", mod = Modifier.weight(1f)) { a.scan() }
            OrangeButton("Connect", enabled = !a.connected, mod = Modifier.weight(1f)) { a.connectSelected() }
            OrangeButton("Disconnect", enabled = a.connected, mod = Modifier.weight(1f)) { a.disconnect() }
        }
        Spacer(Modifier.height(6.dp))
        Text("auto-connects to the last probe on startup · one connection at a time",
            color = T.Dim, fontSize = 10.5.sp)
    }
}

@Composable
fun LogCard(a: MainActivity) {
    SectionCard("Event log") {
        LazyColumn(Modifier.heightIn(max = 150.dp)) {
            items(a.logLines) { s ->
                Text(s, color = T.Dim, fontSize = 10.5.sp, fontFamily = Monospace,
                    modifier = Modifier.padding(vertical = 1.dp))
            }
        }
        Spacer(Modifier.height(8.dp))
        Row(verticalAlignment = Alignment.CenterVertically) {
            OrangeButton("Export CSV log", mod = Modifier.weight(1f)) { a.exportCsv() }
            Spacer(Modifier.width(10.dp))
            Text("${a.csvRows.size} rows", color = T.Dim, fontSize = 11.sp)
        }
    }
}
