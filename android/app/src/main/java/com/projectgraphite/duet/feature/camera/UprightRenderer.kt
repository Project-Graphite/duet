package com.projectgraphite.duet.feature.camera

import android.content.Context
import android.graphics.SurfaceTexture
import android.opengl.EGL14
import android.opengl.EGLConfig
import android.opengl.EGLExt
import android.opengl.GLES11Ext
import android.opengl.GLES20
import android.opengl.Matrix
import android.os.Handler
import android.os.HandlerThread
import android.view.OrientationEventListener
import android.view.Surface
import com.projectgraphite.duet.core.media.VideoSize
import kotlinx.coroutines.android.asCoroutineDispatcher
import kotlinx.coroutines.withContext
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.math.min

class UprightRenderer(context: Context, val output: VideoSize) {
    private val thread = HandlerThread("duet-gl").apply { start() }
    private val handler = Handler(thread.looper)
    private val textureMatrix = FloatArray(16)
    private val transform = FloatArray(16)
    private val quad = ByteBuffer.allocateDirect(QUAD.size * 4).order(ByteOrder.nativeOrder()).asFloatBuffer().apply { put(QUAD).position(0) }
    private var display = EGL14.EGL_NO_DISPLAY
    private var eglContext = EGL14.EGL_NO_CONTEXT
    private var eglSurface = EGL14.EGL_NO_SURFACE
    private var program = 0
    private lateinit var texture: SurfaceTexture
    lateinit var input: Surface
        private set

    @Volatile private var deviceRotation = 0
    @Volatile private var natural = output
    @Volatile private var mirrored = false
    @Volatile private var locked = "auto"

    private val orientation = object : OrientationEventListener(context) {
        override fun onOrientationChanged(degrees: Int) {
            if (degrees != ORIENTATION_UNKNOWN) deviceRotation = (degrees + 45) / 90 * 90 % 360
        }
    }

    suspend fun start(encoder: Surface) = withContext(handler.asCoroutineDispatcher()) {
        display = EGL14.eglGetDisplay(EGL14.EGL_DEFAULT_DISPLAY)
        val version = IntArray(2)
        EGL14.eglInitialize(display, version, 0, version, 1)
        val configs = arrayOfNulls<EGLConfig>(1)
        EGL14.eglChooseConfig(
            display,
            intArrayOf(
                EGL14.EGL_RED_SIZE, 8, EGL14.EGL_GREEN_SIZE, 8, EGL14.EGL_BLUE_SIZE, 8,
                EGL14.EGL_RENDERABLE_TYPE, EGL14.EGL_OPENGL_ES2_BIT, EGLExt.EGL_RECORDABLE_ANDROID, 1, EGL14.EGL_NONE,
            ),
            0, configs, 0, 1, IntArray(1), 0,
        )
        eglContext = EGL14.eglCreateContext(display, configs[0], EGL14.EGL_NO_CONTEXT, intArrayOf(EGL14.EGL_CONTEXT_CLIENT_VERSION, 2, EGL14.EGL_NONE), 0)
        eglSurface = EGL14.eglCreateWindowSurface(display, configs[0], encoder, intArrayOf(EGL14.EGL_NONE), 0)
        EGL14.eglMakeCurrent(display, eglSurface, eglSurface, eglContext)
        program = GLES20.glCreateProgram().also { program ->
            GLES20.glAttachShader(program, shader(GLES20.GL_VERTEX_SHADER, VERTEX_SHADER))
            GLES20.glAttachShader(program, shader(GLES20.GL_FRAGMENT_SHADER, FRAGMENT_SHADER))
            GLES20.glLinkProgram(program)
        }
        val name = IntArray(1).also { GLES20.glGenTextures(1, it, 0) }[0]
        GLES20.glBindTexture(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, name)
        GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR)
        GLES20.glTexParameteri(GLES11Ext.GL_TEXTURE_EXTERNAL_OES, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR)
        texture = SurfaceTexture(name).apply { setOnFrameAvailableListener({ draw() }, handler) }
        input = Surface(texture)
        orientation.enable()
    }

    fun use(capture: VideoSize, sensorOrientation: Int, front: Boolean) {
        texture.setDefaultBufferSize(capture.width, capture.height)
        natural = if (sensorOrientation % 180 == 0) capture else VideoSize(capture.height, capture.width)
        mirrored = front
    }

    fun lock(mode: String) {
        locked = mode
    }

    fun release() {
        orientation.disable()
        handler.post {
            if (::texture.isInitialized) {
                input.release()
                texture.release()
            }
            EGL14.eglMakeCurrent(display, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_CONTEXT)
            EGL14.eglDestroySurface(display, eglSurface)
            EGL14.eglDestroyContext(display, eglContext)
            EGL14.eglTerminate(display)
            thread.quitSafely()
        }
    }

    private fun draw() {
        texture.updateTexImage()
        texture.getTransformMatrix(textureMatrix)
        val rotation = lockedRotation(deviceRotation, locked)
        val image = natural
        val upright = if (rotation % 180 == 0) image else VideoSize(image.height, image.width)
        val scale = min(output.width.toFloat() / upright.width, output.height.toFloat() / upright.height)
        Matrix.setIdentityM(transform, 0)
        Matrix.scaleM(transform, 0, 2 * scale / output.width, 2 * scale / output.height, 1f)
        Matrix.rotateM(transform, 0, -rotation.toFloat(), 0f, 0f, 1f)
        Matrix.scaleM(transform, 0, (if (mirrored) -1f else 1f) * image.width / 2f, image.height / 2f, 1f)
        GLES20.glViewport(0, 0, output.width, output.height)
        GLES20.glClearColor(0f, 0f, 0f, 1f)
        GLES20.glClear(GLES20.GL_COLOR_BUFFER_BIT)
        GLES20.glUseProgram(program)
        GLES20.glUniformMatrix4fv(GLES20.glGetUniformLocation(program, "transform"), 1, false, transform, 0)
        GLES20.glUniformMatrix4fv(GLES20.glGetUniformLocation(program, "textureMatrix"), 1, false, textureMatrix, 0)
        val position = GLES20.glGetAttribLocation(program, "position")
        val coordinate = GLES20.glGetAttribLocation(program, "coordinate")
        quad.position(0)
        GLES20.glVertexAttribPointer(position, 2, GLES20.GL_FLOAT, false, 16, quad)
        GLES20.glEnableVertexAttribArray(position)
        quad.position(2)
        GLES20.glVertexAttribPointer(coordinate, 2, GLES20.GL_FLOAT, false, 16, quad)
        GLES20.glEnableVertexAttribArray(coordinate)
        GLES20.glDrawArrays(GLES20.GL_TRIANGLE_STRIP, 0, 4)
        EGLExt.eglPresentationTimeANDROID(display, eglSurface, texture.timestamp)
        EGL14.eglSwapBuffers(display, eglSurface)
    }

    private fun shader(type: Int, source: String) = GLES20.glCreateShader(type).also {
        GLES20.glShaderSource(it, source)
        GLES20.glCompileShader(it)
    }

    private companion object {
        val QUAD = floatArrayOf(-1f, -1f, 0f, 0f, 1f, -1f, 1f, 0f, -1f, 1f, 0f, 1f, 1f, 1f, 1f, 1f)

        const val VERTEX_SHADER = """
            uniform mat4 transform;
            uniform mat4 textureMatrix;
            attribute vec4 position;
            attribute vec4 coordinate;
            varying vec2 texel;
            void main() {
                gl_Position = transform * position;
                texel = (textureMatrix * coordinate).xy;
            }
        """

        const val FRAGMENT_SHADER = """
            #extension GL_OES_EGL_image_external : require
            precision mediump float;
            varying vec2 texel;
            uniform samplerExternalOES frame;
            void main() {
                gl_FragColor = texture2D(frame, texel);
            }
        """
    }
}
