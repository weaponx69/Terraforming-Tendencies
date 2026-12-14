mergeInto(LibraryManager.library, {
    // Writes into ints the page has accumulated since the last read.
    // Returning a number from a jslib is dropped on this player, so the values go through pointers.
    // wheel: deltaY (positive = scroll down). dx/dy: pointer movement while the right button is held.
    // x/y: canvas pointer in Unity pixels (origin bottom-left). ok: 1 once the page has seen the pointer.
    TT_ReadInput: function (wheelPtr, dxPtr, dyPtr, rightPtr, xPtr, yPtr, okPtr) {
        var w = (typeof window.__ttWheelY === "number") ? window.__ttWheelY : 0;
        var dx = (typeof window.__ttDx === "number") ? window.__ttDx : 0;
        var dy = (typeof window.__ttDy === "number") ? window.__ttDy : 0;
        var right = window.__ttRight ? 1 : 0;
        var x = (typeof window.__ttMx === "number") ? window.__ttMx : 0;
        var y = (typeof window.__ttMy === "number") ? window.__ttMy : 0;
        var ok = window.__ttMok ? 1 : 0;
        window.__ttWheelY = 0;
        window.__ttDx = 0;
        window.__ttDy = 0;
        HEAP32[wheelPtr >> 2] = w | 0;
        HEAP32[dxPtr >> 2] = dx | 0;
        HEAP32[dyPtr >> 2] = dy | 0;
        HEAP32[rightPtr >> 2] = right | 0;
        HEAP32[xPtr >> 2] = x | 0;
        HEAP32[yPtr >> 2] = y | 0;
        HEAP32[okPtr >> 2] = ok | 0;
    }
});
