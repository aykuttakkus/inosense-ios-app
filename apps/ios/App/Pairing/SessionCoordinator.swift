import AVFoundation
import Foundation
import InosenseCore

// PAIRING_API_BASE_URL Xcode Scheme Editor'da ayarlanır (Edit Scheme → Run → Arguments → Environment Variables).
// Değer yoksa veya geçersizse ağ isteği başlamadan Türkçe hata gösterilir; uygulama çökmez.
enum AppConfig {
    static var pairingAPIBaseURL: URL? {
        guard let raw = ProcessInfo.processInfo.environment["PAIRING_API_BASE_URL"] else { return nil }
        return validateAPIBaseURL(raw)
    }
}

// MARK: - Oturum yaşam döngüsü (PairingModel extension)

extension PairingModel {

    // MARK: Arka plan yönetimi

    func handleBackground() {
        guard isSessionRunning else { return }
        stopSession()
        stoppedByBackground = true
    }

    func handleForeground() {
        checkCameraPermission()
        if stoppedByBackground {
            stoppedByBackground = false
            statusMessage = "Uygulama arka plana alındığı için bağlantı kapatıldı.\nWeb sayfasından yeni QR oluşturup tekrar okutun."
            isStatusError = false
        }
    }

    // MARK: Oturum

    func stopSession() {
        sessionGeneration += 1
        sessionTask?.cancel()
        sessionTask = nil

        let proc = processor
        processor = nil
        service.onLandmarkFrame = nil

        let sid    = sessionId
        let token  = phoneAccessToken
        let client = pairingClient

        resetPairingState()
        let svc = service
        let cam = camera
        let str = streamer
        let srv = wsServer
        wsServer = nil
        streamer = nil
        isSessionRunning = false

        processingQueue.async {
            cam.stop()
            svc.stop()
            str?.stop()
            proc?.reset()
        }
        if let srv { Task { await srv.stop() } }

        if let sid, let token, let client {
            Task { try? await client.endSession(sessionId: sid, phoneToken: token) }
        }
    }

    // MARK: QR → oturum köprüsü

    func maybeStart() {
        guard sheetDismissed, scannerStopped, pendingPairingInfo != nil else { return }
        sheetDismissed = false
        scannerStopped = false
        startPairingConnect()
    }

    // MARK: - Private

    private func startSession() {
        guard cameraPermission == .authorized else {
            cameraPermission = .denied
            return
        }
        if wsServer == nil {
            do {
                let srv = try WebSocketServer()
                wsServer = srv
                streamer = Streamer(server: srv, processingQueue: processingQueue)
                wsServerInitError = nil
            } catch {
                wsServerInitError = error
            }
        }
        launchSession()
    }

    private func launchSession() {
        sessionGeneration += 1
        let expectedGen = sessionGeneration
        sessionTask?.cancel()

        let proc = TrackingProcessor(queue: processingQueue)
        self.processor = proc

        service.onLandmarkFrame = { [weak proc] frame in
            proc?.handleFrame(frame)
        }

        let svc      = service
        let cam      = camera
        let pq       = processingQueue
        let initErr  = wsServerInitError
        let curStr   = streamer
        let srv      = wsServer
        let selCam   = selectedCamera
        let sid      = sessionId
        let verifier = connectionTokenVerifier
        let tok      = phoneAccessToken
        let client   = pairingClient
        pq.async { [weak self, weak proc] in
            guard let proc else { return }
            do {
                try svc.start()

                if let str = curStr {
                    str.onControlCommand = { [weak proc] cmd in
                        proc?.handleControlCommand(cmd)
                    }
                    proc.start(streamer: str)
                    str.prepareStart(sessionId: sid, connectionTokenVerifier: verifier)
                }

                do {
                    cam.configure { [weak svc] sampleBuffer, orientation in
                        svc?.detectAsync(sampleBuffer: sampleBuffer, orientation: orientation)
                    }
                    try cam.start(position: selCam)
                } catch {
                    Task { @MainActor [weak self] in
                        guard let self, self.sessionGeneration == expectedGen else { return }
                        self.statusMessage = "Kamera başlatma hatası: \(error.localizedDescription)"
                        self.isStatusError = true
                        self.isSessionRunning = false
                    }
                    svc.stop()
                    return
                }

                Task { @MainActor [weak self] in
                    guard let self, self.sessionGeneration == expectedGen else { return }
                    self.isSessionRunning = true
                    self.isStatusError = false
                    self.statusMessage = nil
                }

                if let err = initErr {
                    Task { @MainActor [weak self] in
                        guard let self, self.sessionGeneration == expectedGen else { return }
                        self.statusMessage = "WebSocket başlatma hatası: \(err.localizedDescription)"
                        self.isStatusError = true
                    }
                    return
                }

                Task { @MainActor [weak self, weak proc] in
                    guard let self, let proc,
                          self.processor === proc,
                          self.sessionGeneration == expectedGen else { return }
                    guard let str = curStr, let srv else { return }

                    self.sessionTask = Task { [weak self, weak proc] in

                        let a1 = await MainActor.run { [weak self, weak proc] in
                            guard let self, let proc else { return false }
                            return self.processor === proc && self.sessionGeneration == expectedGen
                        }
                        guard a1, !Task.isCancelled else { return }

                        let port: UInt16
                        do { port = try await str.startServer() } catch {
                            await MainActor.run { [weak self, weak proc] in
                                guard let self, let proc,
                                      self.processor === proc,
                                      self.sessionGeneration == expectedGen else { return }
                                self.statusMessage = "WebSocket dinleyici hatası: \(error.localizedDescription)"
                                self.isStatusError = true
                            }
                            return
                        }

                        let a2 = await MainActor.run { [weak self, weak proc] in
                            guard let self, let proc else { return false }
                            return self.processor === proc && self.sessionGeneration == expectedGen
                        }
                        guard a2, !Task.isCancelled else {
                            pq.async { str.stop() }
                            await srv.stop()
                            return
                        }

                        guard let sid, let tok, let client else { return }
                        do {
                            let interfaces = try NetworkAddress.allInterfaces()
                            guard let host = NetworkAddress.selectWiFiAddress(from: interfaces) else {
                                await MainActor.run { [weak self, weak proc] in
                                    guard let self, let proc,
                                          self.processor === proc,
                                          self.sessionGeneration == expectedGen else { return }
                                    self.stopSession()
                                    self.statusMessage = "Wi-Fi adresi bulunamadı."
                                    self.isStatusError = true
                                }
                                return
                            }
                            try await client.registerEndpoint(
                                sessionId: sid, phoneToken: tok, host: host, port: port
                            )
                        } catch {
                            await MainActor.run { [weak self, weak proc] in
                                guard let self, let proc,
                                      self.processor === proc,
                                      self.sessionGeneration == expectedGen else { return }
                                self.stopSession()
                                self.statusMessage = "Endpoint kaydı başarısız."
                                self.isStatusError = true
                            }
                            return
                        }

                        let a3 = await MainActor.run { [weak self, weak proc] in
                            guard let self, let proc else { return false }
                            return self.processor === proc && self.sessionGeneration == expectedGen
                        }
                        guard a3, !Task.isCancelled else { return }
                    }
                }
            } catch {
                Task { @MainActor [weak self] in
                    guard let self, self.sessionGeneration == expectedGen else { return }
                    self.processor = nil
                    self.service.onLandmarkFrame = nil
                    self.isSessionRunning = false
                    self.statusMessage = error.localizedDescription
                    self.isStatusError = true
                }
            }
        }
    }

    private func startPairingConnect() {
        guard let info = pendingPairingInfo,
              let baseURL = AppConfig.pairingAPIBaseURL else { return }
        pendingPairingInfo = nil
        statusMessage = "Eşleştiriliyor…"
        isStatusError = false
        let client = PairingClient(baseURL: baseURL)
        pairingClient = client
        sessionId = info.sessionId
        Task { [weak self] in
            guard let self else { return }
            do {
                let response = try await client.join(
                    sessionId: info.sessionId,
                    pairingToken: info.pairingToken
                )
                await MainActor.run {
                    self.phoneAccessToken = response.phoneAccessToken
                    self.connectionTokenVerifier = response.connectionTokenVerifier
                }
                self.startSession()
            } catch {
                await MainActor.run {
                    self.resetPairingState()
                    self.statusMessage = "Eşleştirme başarısız."
                    self.isStatusError = true
                }
            }
        }
    }

    private func resetPairingState() {
        sessionId = nil
        phoneAccessToken = nil
        connectionTokenVerifier = nil
        pairingClient = nil
        pendingPairingInfo = nil
        sheetDismissed = false
        scannerStopped = false
    }
}
