package com.projectgraphite.duet.feature.camera

import android.Manifest
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.size
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import com.projectgraphite.duet.ui.ButtonStyle
import com.projectgraphite.duet.ui.ChecklistRow
import com.projectgraphite.duet.ui.GraphiteButton

@Composable
fun CameraPermissionRow(camera: CameraFeature, resumeCount: Int) {
    val context = LocalContext.current
    val state by camera.state.collectAsState()
    val permissionLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { }
    val granted = remember(resumeCount) { context.checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED }
    LaunchedEffect(state) {
        if (state == CameraState.Permission && !granted) permissionLauncher.launch(Manifest.permission.CAMERA)
    }
    ChecklistRow("Camera", "Lets your PC use this phone as a webcam", granted, "Allow") {
        permissionLauncher.launch(Manifest.permission.CAMERA)
    }
}

@Composable
fun StopCameraButton(camera: CameraFeature) {
    val state by camera.state.collectAsState()
    if (state != CameraState.Streaming) return
    GraphiteButton("Stop camera", ButtonStyle.Secondary, true, Modifier.fillMaxWidth()) { camera.stopCamera() }
    Spacer(Modifier.size(8.dp))
}
