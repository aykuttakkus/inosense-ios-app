import AVFoundation
import SwiftUI
import UIKit

// MARK: - View

struct Pairing: View {
    @StateObject private var vm = PairingModel()
    @Environment(\.scenePhase) private var scenePhase

    var body: some View {
        ZStack {
            Color.white.ignoresSafeArea()
            content
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .onAppear {
            vm.checkCameraPermission()
        }
        .onChange(of: scenePhase) { phase in
            if phase == .background  { vm.handleBackground() }
            else if phase == .active { vm.handleForeground() }
        }
        .sheet(isPresented: $vm.isShowingQRScanner,
               onDismiss: { vm.onSheetDismissed() }) {
            ZStack(alignment: .topTrailing) {
                QRScanner(
                    onCapture: { vm.handleQRCapture($0) },
                    onError: { _ in vm.isShowingQRScanner = false },
                    onStopped: { vm.onScannerStopped() }
                )
                Button { vm.isShowingQRScanner = false } label: {
                    Image(systemName: "xmark")
                        .font(.system(size: 16, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(12)
                        .background(Color.black.opacity(0.6))
                        .clipShape(Circle())
                }
                .padding(.top, 56)
                .padding(.trailing, 20)
            }
            .ignoresSafeArea()
        }
    }

    @ViewBuilder
    private var content: some View {
        switch vm.cameraPermission {
        case .authorized:
            if vm.isSessionRunning { activeView } else { idleView }
        case .notDetermined:
            idleView
        default:
            deniedView
        }
    }

    private var idleView: some View {
        ZStack {
            // Katman 1: QR butonu — ZStack default .center → gerçek ekran merkezi
            VStack(spacing: 14) {
                Button(action: { vm.openQRScanner() }) {
                    Image(systemName: "qrcode")
                        .font(.system(size: 52, weight: .medium))
                        .foregroundColor(.white)
                        .frame(width: 128, height: 128)
                        .background(Color.black)
                        .clipShape(Circle())
                }
                Text("QR'ı okut")
                    .font(.body)
                    .foregroundColor(Color.black)
            }

            // Katman 2: Kamera seçici — tam üstte, butona bağımsız
            VStack {
                cameraPickerView
                    .padding(.top, 56)
                Spacer()
            }

            // Katman 3: Durum mesajı — tam altta, butona bağımsız
            VStack {
                Spacer()
                Group {
                    if let msg = vm.statusMessage {
                        Text(msg)
                            .font(.footnote)
                            .foregroundColor(vm.isStatusError ? .red : Color(white: 0.45))
                            .multilineTextAlignment(.center)
                            .padding(.horizontal, 32)
                    } else {
                        Color.clear
                    }
                }
                .frame(minHeight: 40)
                .padding(.bottom, 40)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    // Kompakt kapsül tabanlı kamera seçici
    private var cameraPickerView: some View {
        HStack(spacing: 0) {
            ForEach(
                [(AVCaptureDevice.Position.front, "Ön"),
                 (AVCaptureDevice.Position.back,  "Arka")],
                id: \.0.rawValue
            ) { position, label in
                let selected = vm.selectedCamera == position
                Button {
                    vm.selectedCamera = position
                } label: {
                    Text(label)
                        .font(.subheadline.weight(selected ? .semibold : .regular))
                        .foregroundColor(selected ? .white : Color(white: 0.45))
                        .padding(.horizontal, 20)
                        .padding(.vertical, 7)
                        .background(selected ? Color.black : Color.clear)
                        .clipShape(Capsule())
                }
                .buttonStyle(.plain)
            }
        }
        .padding(3)
        .background(Color(white: 0.94))
        .clipShape(Capsule())
    }

    private var activeView: some View {
        VStack {
            Spacer()
            VStack(spacing: 6) {
                Text("El takibi açık")
                    .font(.subheadline.weight(.medium))
                    .foregroundColor(Color(white: 0.4))
                Text("Takibin kesilmemesi için uygulamayı ön planda tutun.")
                    .font(.footnote)
                    .foregroundColor(Color(white: 0.55))
                    .multilineTextAlignment(.center)
                    .padding(.horizontal, 32)
            }
            .padding(.bottom, 16)
            Button(action: { vm.stopSession() }) {
                Text("Bağlantıyı Kapat")
                    .font(.headline)
                    .foregroundColor(.white)
                    .padding(.horizontal, 48)
                    .padding(.vertical, 18)
            }
            .background(Color.red)
            .cornerRadius(14)
            Spacer()
        }
    }

    private var deniedView: some View {
        VStack(spacing: 16) {
            Text("Kamera erişimi gerekli")
                .font(.headline)
            Text("El takibini kullanmak için kamera izni gereklidir.")
                .font(.subheadline)
                .foregroundColor(Color(white: 0.45))
                .multilineTextAlignment(.center)
            Button("Ayarlar'a Git") {
                guard let url = URL(string: UIApplication.openSettingsURLString) else { return }
                UIApplication.shared.open(url)
            }
            .buttonStyle(.bordered)
        }
        .padding(32)
    }
}

#Preview {
    Pairing()
}
