"""左手デバイス(ELECOM VR Remote)が送ってくる信号をそのまま表示する。macOS用。

OSがキーとして解釈しないボタンも拾える。このデバイス以外の入力は読まない。
対象の機器はconfig.pyのREMOTE_VENDOR_ID / REMOTE_PRODUCT_ID。
システム設定 → プライバシーとセキュリティ → 入力監視 で、実行するアプリ(VS Codeなど)を許可する。
終了は Ctrl+C。
"""
import time

import remote

PAGES = {0x01: "マウス/スティック", 0x07: "キーボード", 0x09: "ボタン", 0x0C: "特殊キー", 0x0D: "タッチ"}
values = {}       # (page, usage) -> 直前の値
last_shown = {}   # 連続して届く座標を間引くため


def describe(page, usage, value):
    """表示する文字列。表示しないものはNone。"""
    if usage in (0, 0xFFFFFFFF) or (page == 0x07 and not 4 <= usage <= 0xE7):
        return None  # 中身のない詰め物
    key = (page, usage)
    moving = (page == 0x01 and usage in (0x30, 0x31, 0x38)) or (page == 0x0D and usage in (0x30, 0x31))
    if moving:
        if time.monotonic() - last_shown.get(key, 0) < 0.3 or value == values.get(key):
            return None
        last_shown[key] = time.monotonic()
    elif value == values.get(key, 0):
        return None  # 変化したときだけ
    values[key] = value
    return f"{PAGES.get(page, 'その他')} (page=0x{page:02X} usage=0x{usage:02X}) 値={value}"


def on_input(page, usage, value):
    message = describe(page, usage, value)
    if message:
        print(f"{time.strftime('%H:%M:%S')}  {message}", flush=True)


def main():
    try:
        remote.open_device(on_input)
    except OSError as e:
        raise SystemExit(str(e))
    print("調べたいボタンを、1つずつ2秒ほど間をあけて押してください。終了は Ctrl+C。", flush=True)
    try:
        while True:  # 短く区切って、Ctrl+Cが効くようにする
            remote.pump(0.2)
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
