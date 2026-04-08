package com.reactiontimer.client

import android.util.Log
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.io.BufferedReader
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.io.PrintWriter
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.net.Socket

class NetworkController(private val nodeId: String, private val callback: NetworkCallback) {
    private val TAG = "NetworkController"
    private var tcpSocket: Socket? = null
    private var writer: PrintWriter? = null
    private var reader: BufferedReader? = null

    interface NetworkCallback {
        fun onConnected(serverName: String)
        fun onStateChange(state: String)
        fun onSyncComplete(offset: Long)
    }

    suspend fun discoverAndConnect() = withContext(Dispatchers.IO) {
        try {
            Log.d(TAG, "Starting UDP discovery on 8888...")
            val udpSocket = DatagramSocket(8888)
            udpSocket.soTimeout = 10000 // 10 seconds timeout
            val buffer = ByteArray(1024)
            val packet = DatagramPacket(buffer, buffer.size)

            udpSocket.receive(packet)
            val data = String(packet.data, 0, packet.length).trim()
            Log.d(TAG, "Received UDP: $data")
            udpSocket.close()

            val json = JSONObject(data)
            if (json.getString("type") == "DISCOVER") {
                val payload = json.getJSONObject("payload")
                val port = payload.getInt("tcpPort")
                val serverIp = packet.address.hostAddress

                Log.d(TAG, "Connecting to TCP at $serverIp:$port")
                connectTcp(serverIp, port, payload.getString("serverName"))
            }

        } catch (e: Exception) {
            Log.e(TAG, "Discovery error: ${e.message}")
        }
    }

    private suspend fun connectTcp(ip: String?, port: Int, serverName: String) = withContext(Dispatchers.IO) {
        if (ip == null) return@withContext
        try {
            tcpSocket = Socket(InetAddress.getByName(ip), port)
            writer = PrintWriter(OutputStreamWriter(tcpSocket!!.getOutputStream()), true)
            reader = BufferedReader(InputStreamReader(tcpSocket!!.getInputStream()))

            Log.d(TAG, "TCP Connected")
            callback.onConnected(serverName)

            // Send Identify
            val idPayload = JSONObject()
            idPayload.put("type", "IDENTIFY")
            val idInner = JSONObject()
            idInner.put("nodeId", nodeId)
            idPayload.put("payload", idInner)
            sendTCP(idPayload.toString())

            // Loop
            while (true) {
                val line = reader?.readLine() ?: break
                handleMessage(line)
            }
        } catch (e: Exception) {
            Log.e(TAG, "TCP Error: ${e.message}")
        } finally {
            tcpSocket?.close()
        }
    }

    private fun sendTCP(msg: String) {
        writer?.println(msg)
    }

    fun sendSyncReq() {
        val t0 = System.currentTimeMillis()
        val payload = JSONObject()
        payload.put("type", "SYNC_REQ")
        val inner = JSONObject()
        inner.put("t0", t0)
        payload.put("payload", inner)
        sendTCP(payload.toString())
    }

    fun sendTap(timestamp: Long) {
        val payload = JSONObject()
        payload.put("type", "TAP")
        val inner = JSONObject()
        inner.put("nodeId", nodeId)
        inner.put("timestamp", timestamp)
        payload.put("payload", inner)
        sendTCP(payload.toString())
    }

    private fun handleMessage(jsonStr: String) {
        try {
            val json = JSONObject(jsonStr)
            val type = json.getString("type")
            val payload = json.getJSONObject("payload")

            when (type) {
                "SYNC_ACK" -> {
                    val t0 = payload.getLong("t0")
                    val t1 = payload.getLong("t1")
                    val t2 = payload.getLong("t2")
                    val t3 = System.currentTimeMillis()
                    
                    val offset = ((t1 - t0) + (t2 - t3)) / 2
                    Log.d(TAG, "Sync offset calculated: $offset ms")
                    callback.onSyncComplete(offset)
                }
                "STATE_CHANGE" -> {
                    callback.onStateChange(payload.getString("state"))
                }
            }
        } catch (e: Exception) {
            Log.e(TAG, "Error parsing TCP message: ${e.message}")
        }
    }
}
