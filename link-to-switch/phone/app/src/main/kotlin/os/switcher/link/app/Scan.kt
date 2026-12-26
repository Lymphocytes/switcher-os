package os.switcher.link.app

import android.Manifest
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.core.*
import androidx.camera.core.resolutionselector.ResolutionSelector
import androidx.camera.core.resolutionselector.ResolutionStrategy
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import com.google.zxing.*
import com.google.zxing.common.HybridBinarizer
import com.google.zxing.qrcode.QRCodeReader
import os.switcher.link.core.PairLink
import java.util.concurrent.Executors

/** Finds a QR code in a grey picture. Also tries it inside out, for dark screens. */
fun readQr(grey: ByteArray, stride: Int, w: Int, h: Int): String? {
    val src = PlanarYUVLuminanceSource(grey, stride, h, 0, 0, w, h, false)
    for (s in listOf(src, src.invert())) try { return QRCodeReader().decode(BinaryBitmap(HybridBinarizer(s)), mapOf(DecodeHintType.TRY_HARDER to true)).text } catch (e: ReaderException) { }
    return null
}

@Composable fun Scan(a: MainActivity) = Column(Modifier.fillMaxSize().safeDrawingPadding().padding(horizontal = 20.dp, vertical = 12.dp), Arrangement.spacedBy(14.dp)) {
    val l = LocalLook.current; var ok by remember { mutableStateOf(Hub.has(Manifest.permission.CAMERA)) }; var wrong by remember { mutableStateOf(false) }
    val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { ok = it }
    LaunchedEffect(Unit) { if (!ok) ask.launch(Manifest.permission.CAMERA) }
    Top("Scan the code", { a.page.value = Page.Home })
    T("Point the camera at the code under Add a phone on your PC.", 16.sp, color = l.mist)
    if (ok) Box(Modifier.fillMaxWidth().weight(1f).clip(shape(24.dp)).border(3.dp, l.edge.copy(alpha = .7f), shape(24.dp))) {
        val pool = remember { Executors.newSingleThreadExecutor() }; var provider by remember { mutableStateOf<ProcessCameraProvider?>(null) }
        DisposableEffect(Unit) { onDispose { provider?.unbindAll(); pool.shutdown() } }
        AndroidView({ c ->
            PreviewView(c).also { v ->
                val f = ProcessCameraProvider.getInstance(c)
                f.addListener({
                    val p = runCatching { f.get() }.getOrNull() ?: return@addListener; provider = p
                    val size = ResolutionSelector.Builder().setResolutionStrategy(ResolutionStrategy(android.util.Size(1280, 720), ResolutionStrategy.FALLBACK_RULE_CLOSEST_HIGHER_THEN_LOWER)).build()
                    val see = Preview.Builder().build().apply { surfaceProvider = v.surfaceProvider }
                    val read = ImageAnalysis.Builder().setResolutionSelector(size).setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST).build(); var done = false
                    read.setAnalyzer(pool) { i -> i.use {
                        val y = i.planes[0]; val d = ByteArray(y.buffer.remaining()).also(y.buffer::get)
                        val t = readQr(if (d.size < y.rowStride * i.height) d.copyOf(y.rowStride * i.height) else d, y.rowStride, i.width, i.height) ?: return@use
                        val link = PairLink.read(t)
                        if (link == null) App.ui.post { wrong = true } else if (!done) { done = true; App.ui.post { p.unbindAll(); a.page.value = Page.Home; a.pair(link) } }
                    } }
                    runCatching { p.unbindAll(); p.bindToLifecycle(a, CameraSelector.DEFAULT_BACK_CAMERA, see, read) }
                }, ContextCompat.getMainExecutor(c))
            }
        }, Modifier.fillMaxSize())
    } else Box(Modifier.fillMaxWidth().weight(1f), Alignment.Center) { Column(verticalArrangement = Arrangement.spacedBy(12.dp)) { T("The camera isn't allowed.", 18.sp, true); Big("Allow the camera") { a.request(Manifest.permission.CAMERA) } } }
    if (wrong) T("That's a different code. Use the one under Add a phone.", 16.sp, true, color = l.warn)
    Big("Pair without the camera", quiet = true) { a.page.value = Page.Find }
}
