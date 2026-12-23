package com.projectgraphite.duet.core

import android.app.Activity
import android.app.Application
import android.app.KeyguardManager
import android.content.Intent
import android.graphics.Color
import android.hardware.biometrics.BiometricManager
import android.hardware.biometrics.BiometricPrompt
import android.os.Build
import android.os.Bundle
import android.os.CancellationSignal
import android.view.View
import android.view.ViewGroup
import androidx.activity.ComponentActivity
import com.projectgraphite.duet.R
import androidx.activity.result.ActivityResultLauncher
import androidx.activity.result.contract.ActivityResultContracts

interface Locked

class AppLock(private val enabled: () -> BooleanPreference) : Application.ActivityLifecycleCallbacks {
    private var started = 0
    private var locked = true
    private var asking: Activity? = null

    fun set(on: Boolean) {
        enabled().set(on)
        locked = false
    }

    private fun guards(activity: Activity) = activity is Locked && locked && enabled().state.value &&
        activity.getSystemService(KeyguardManager::class.java).isDeviceSecure

    override fun onActivityStarted(activity: Activity) {
        started++
        if (guards(activity)) cover(activity)
    }

    override fun onActivityResumed(activity: Activity) {
        hideInRecents(activity)
        if (!guards(activity)) uncover(activity)
        else if (asking == null && activity is ComponentActivity) ask(activity)
    }

    override fun onActivityStopped(activity: Activity) {
        started--
        if (started == 0 && asking == null && !activity.isChangingConfigurations) locked = true
    }

    override fun onActivityDestroyed(activity: Activity) {
        if (asking === activity) asking = null
    }

    @Suppress("DEPRECATION")
    private fun ask(activity: ComponentActivity) {
        asking = activity
        if (Build.VERSION.SDK_INT >= 30) {
            BiometricPrompt.Builder(activity)
                .setTitle(activity.getString(R.string.app_lock_title))
                .setAllowedAuthenticators(BiometricManager.Authenticators.BIOMETRIC_STRONG or BiometricManager.Authenticators.DEVICE_CREDENTIAL)
                .build()
                .authenticate(CancellationSignal(), activity.mainExecutor, object : BiometricPrompt.AuthenticationCallback() {
                    override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) = answer(activity, true)
                    override fun onAuthenticationError(errorCode: Int, errString: CharSequence) = answer(activity, false)
                })
            return
        }
        val intent = activity.getSystemService(KeyguardManager::class.java).createConfirmDeviceCredentialIntent(activity.getString(R.string.app_lock_title), null)
            ?: return answer(activity, true)
        var launcher: ActivityResultLauncher<Intent>? = null
        launcher = activity.activityResultRegistry.register("duet.unlock", ActivityResultContracts.StartActivityForResult()) {
            launcher?.unregister()
            answer(activity, it.resultCode == Activity.RESULT_OK)
        }
        launcher.launch(intent)
    }

    private fun answer(activity: Activity, unlocked: Boolean) {
        if (asking !== activity) return
        asking = null
        if (unlocked) {
            locked = false
            uncover(activity)
        } else {
            activity.finishAffinity()
        }
    }

    private fun hideInRecents(activity: Activity) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU && activity is Locked) activity.setRecentsScreenshotEnabled(!enabled().state.value)
    }

    private fun cover(activity: Activity) {
        val decor = activity.window.decorView as ViewGroup
        if (decor.findViewWithTag<View>(COVER) != null) return
        decor.addView(View(activity).apply {
            tag = COVER
            isClickable = true
            setBackgroundColor(Color.BLACK)
        }, ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))
    }

    private fun uncover(activity: Activity) {
        val decor = activity.window.decorView as ViewGroup
        decor.findViewWithTag<View>(COVER)?.let(decor::removeView)
    }

    override fun onActivityCreated(activity: Activity, savedInstanceState: Bundle?) = Unit
    override fun onActivityPaused(activity: Activity) = hideInRecents(activity)
    override fun onActivitySaveInstanceState(activity: Activity, outState: Bundle) = Unit

    private companion object {
        const val COVER = "duet.lock"
    }
}
