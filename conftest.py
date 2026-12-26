# Tests never use the data of an installed Agent Hub.
import os
import tempfile

os.environ.setdefault("AGENT_HUB_HOME", tempfile.mkdtemp(prefix="agent-hub-test-"))
