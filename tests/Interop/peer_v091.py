"""Replay the .NET Agent's 0.9.1 button example in the pinned Python renderer."""

import json
import sys
from pathlib import Path

from a2ui.core import MessageProcessor, NodeResolver
from a2ui.core.basic_catalog.v0_9 import BasicCatalog


def replay(messages):
    actions = []
    processor = MessageProcessor([BasicCatalog()], action_handler=actions.append)
    processor.process_messages(messages)
    surface_id = messages[0]["createSurface"]["surfaceId"]
    resolver = NodeResolver(processor.model.get_surface(surface_id))
    try:
        button = next(node for node in resolver.root.props["children"] if node.component_id == "action_button")
        button.props["action"]()
        (action,) = actions
        return {"version": messages[0]["version"], "action": action}
    finally:
        resolver.dispose()


if __name__ == "__main__":
    source, target = map(Path, sys.argv[1:])
    target.write_text(json.dumps(replay(json.loads(source.read_text(encoding="utf-8")))), encoding="utf-8")
