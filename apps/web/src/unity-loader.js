let _unityLoadPromise = null;
let _unityReady       = false;

export function isUnityReady() { return _unityReady; }

export function loadUnity(unityCanvas) {
  if (_unityReady)       return Promise.resolve();
  if (_unityLoadPromise) return _unityLoadPromise;
  _unityLoadPromise = new Promise((resolve, reject) => {
    const s = document.createElement('script');
    s.src = `./unity/WebGL/Build/WebGL.loader.js?v=${window.UNITY_V}`;
    s.onload = () => createUnityInstance(unityCanvas, {
      dataUrl:      `./unity/WebGL/Build/WebGL.data?v=${window.UNITY_V}`,
      frameworkUrl: `./unity/WebGL/Build/WebGL.framework.js?v=${window.UNITY_V}`,
      codeUrl:      `./unity/WebGL/Build/WebGL.wasm?v=${window.UNITY_V}`,
    }).then(resolve, reject);
    s.onerror = () => reject(new Error('Unity loader yüklenemedi'));
    document.head.appendChild(s);
  });
  _unityLoadPromise
    .then(() => { _unityReady = true; })
    .catch(() => { _unityLoadPromise = null; });
  return _unityLoadPromise;
}
