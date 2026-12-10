"""左手デバイス(Bluetoothリモコン)の入力を直接読む。macOS用。指定した機器以外の入力は読まない。

システム設定 → プライバシーとセキュリティ → 入力監視 で、実行するアプリ(VS Codeなど)の許可が必要。
"""
import ctypes
from ctypes import c_void_p, c_int32, c_uint32, c_long

import objc
from Foundation import NSDictionary

import config

iokit = ctypes.CDLL("/System/Library/Frameworks/IOKit.framework/IOKit")
cf = ctypes.CDLL("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")
CALLBACK = ctypes.CFUNCTYPE(None, c_void_p, c_int32, c_void_p, c_void_p)


def _declare(lib, name, restype, *argtypes):
    f = getattr(lib, name)
    f.restype, f.argtypes = restype, argtypes


_declare(iokit, "IOHIDManagerCreate", c_void_p, c_void_p, c_uint32)
_declare(iokit, "IOHIDManagerSetDeviceMatching", None, c_void_p, c_void_p)
_declare(iokit, "IOHIDManagerRegisterInputValueCallback", None, c_void_p, CALLBACK, c_void_p)
_declare(iokit, "IOHIDManagerScheduleWithRunLoop", None, c_void_p, c_void_p, c_void_p)
_declare(iokit, "IOHIDManagerOpen", c_int32, c_void_p, c_uint32)
_declare(iokit, "IOHIDValueGetElement", c_void_p, c_void_p)
_declare(iokit, "IOHIDValueGetIntegerValue", c_long, c_void_p)
_declare(iokit, "IOHIDElementGetUsagePage", c_uint32, c_void_p)
_declare(iokit, "IOHIDElementGetUsage", c_uint32, c_void_p)
_declare(cf, "CFRunLoopGetCurrent", c_void_p)
_declare(cf, "CFRunLoopRunInMode", c_int32, c_void_p, ctypes.c_double, ctypes.c_bool)

_MODE = c_void_p.in_dll(cf, "kCFRunLoopDefaultMode")
_keep = []  # コールバックが解放されないように持っておく


def open_device(on_input):
    """入力があるたびに on_input(page, usage, value) を呼ぶ。呼ばれるのはpump()の間。開けなければOSError。"""
    @CALLBACK
    def callback(context, result, sender, value):
        element = iokit.IOHIDValueGetElement(value)
        on_input(iokit.IOHIDElementGetUsagePage(element), iokit.IOHIDElementGetUsage(element),
                 iokit.IOHIDValueGetIntegerValue(value))

    manager = iokit.IOHIDManagerCreate(None, 0)
    matching = NSDictionary.dictionaryWithDictionary_(
        {"VendorID": config.REMOTE_VENDOR_ID, "ProductID": config.REMOTE_PRODUCT_ID})
    iokit.IOHIDManagerSetDeviceMatching(manager, objc.pyobjc_id(matching))
    iokit.IOHIDManagerRegisterInputValueCallback(manager, callback, None)
    iokit.IOHIDManagerScheduleWithRunLoop(manager, cf.CFRunLoopGetCurrent(), _MODE)
    status = iokit.IOHIDManagerOpen(manager, 0)
    if status != 0:
        raise OSError(f"リモコンを開けません(0x{status & 0xFFFFFFFF:08X})。"
                      "システム設定の「入力監視」で許可して、アプリを再起動してください")
    _keep.append(callback)


def pump(seconds=0.0):
    """届いた入力を処理する。"""
    cf.CFRunLoopRunInMode(_MODE, seconds, False)


class FireButtons:
    """config.REMOTE_FIRE_BUTTONSのボタンが押されたかを調べる。"""

    def __init__(self):
        self.count = 0
        open_device(self.on_input)

    def on_input(self, page, usage, value):
        if value == 1 and (page, usage) in config.REMOTE_FIRE_BUTTONS:
            self.count += 1

    def pressed(self):
        """前に呼んでから押されていればTrue。"""
        pump()
        count, self.count = self.count, 0
        return count > 0
