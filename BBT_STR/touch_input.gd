extends Node

# Forward viewport coordinates before the parent game interprets a second
# finger as a two-finger inspect. C# decides whether this pad owns the event.
signal pad_touch(event: InputEvent)

func _input(event: InputEvent) -> void:
    if event is InputEventScreenTouch or event is InputEventScreenDrag:
        pad_touch.emit(event)
