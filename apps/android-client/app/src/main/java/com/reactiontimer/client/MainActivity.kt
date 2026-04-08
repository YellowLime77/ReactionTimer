package com.reactiontimer.client

import android.os.Bundle
import android.util.Log
import android.view.MotionEvent
import android.view.WindowManager
import androidx.appcompat.app.AppCompatActivity
import androidx.lifecycle.lifecycleScope
import com.reactiontimer.client.databinding.ActivityMainBinding
import kotlinx.coroutines.launch

class MainActivity : AppCompatActivity(), NetworkController.NetworkCallback {
    private lateinit var binding: ActivityMainBinding
    private val TAG = "ReactionTimer"
    private lateinit var networkController: NetworkController

    // Basic nodeId (could be selected by user, but random for now)
    private val nodeId = "Phone_${System.currentTimeMillis() % 1000}"
    private var clockOffset: Long = 0

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        
        // Keep screen on
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)

        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)

        networkController = NetworkController(nodeId, this)

        // Start discovery sequence
        lifecycleScope.launch {
            networkController.discoverAndConnect()
        }

        // Setup ACTION_DOWN listener intercepting as early as possible
        binding.mainLayout.setOnTouchListener { _, event ->
            if (event.action == MotionEvent.ACTION_DOWN) {
                val timestamp = System.currentTimeMillis()
                Log.d(TAG, "Touch ACTION_DOWN at $timestamp")
                networkController.sendTap(timestamp)
                true
            } else {
                false
            }
        }
    }

    override fun onConnected(serverName: String) {
        runOnUiThread {
            binding.statusText.text = "Connected to $serverName"
        }
        // Send Sync Req
        networkController.sendSyncReq()
    }

    override fun onStateChange(state: String) {
        runOnUiThread {
            when (state) {
                "IDLE" -> binding.mainLayout.setBackgroundColor(0xFF2E3440.toInt())
                "ANTICIPATION" -> binding.mainLayout.setBackgroundColor(0xFFEBCB8B.toInt())
                "GO" -> binding.mainLayout.setBackgroundColor(0xFFA3BE8C.toInt())
            }
            binding.statusText.text = "State: $state"
        }
    }

    override fun onSyncComplete(offset: Long) {
        clockOffset = offset
        Log.d(TAG, "Clock synced with offset: $offset")
    }
}

