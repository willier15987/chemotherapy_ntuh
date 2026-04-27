"""
Blender MCP socket helper — 在 Bash 中用 python .blender_socket.py '<cmd_json>' 呼叫
正確協定：純 JSON，無 length prefix，送到 localhost:9876
"""
import socket, json, sys

def send(cmd: dict, host='localhost', port=9876, timeout=60) -> dict:
    s = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    s.settimeout(timeout)
    s.connect((host, port))
    s.sendall(json.dumps(cmd).encode('utf-8'))
    chunks = []
    while True:
        try:
            chunk = s.recv(8192)
            if not chunk:
                break
            chunks.append(chunk)
            try:
                result = json.loads(b''.join(chunks).decode('utf-8'))
                return result
            except json.JSONDecodeError:
                continue
        except socket.timeout:
            break
    s.close()
    raise Exception('No valid JSON response received')

if __name__ == '__main__':
    cmd = json.loads(sys.argv[1])
    result = send(cmd)
    print(json.dumps(result, indent=2, ensure_ascii=False))
