# Tests never use the data of an installed NovaHub.
import os
import sys
import tempfile
from pathlib import Path

os.environ.setdefault("AGENT_HUB_HOME", tempfile.mkdtemp(prefix="agent-hub-test-"))
sys.path.insert(0, str(Path(__file__).resolve().parent.parent/"service"))
