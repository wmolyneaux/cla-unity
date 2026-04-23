# curl recipes

Drop-in commands for the most common operations.

## Status check

```bash
curl http://localhost:7787/status
```

## Wait for Editor to be ready

```bash
until curl -s http://localhost:7787/status | grep -q '"ready":true'; do sleep 2; done
echo "ready"
```

## Trigger a menu item

```bash
curl -X POST http://localhost:7787/menu \
     -H "Content-Type: application/json" \
     -d '{"path":"File/Save"}'
```

## Invoke a static method (reflection)

```bash
curl -X POST http://localhost:7787/invoke \
     -H "Content-Type: application/json" \
     -d '{"type":"YourNamespace.YourClass","method":"YourStaticMethod"}'
```

## Tail the Console

```bash
curl "http://localhost:7787/console?limit=100"
```

## Refresh assets after editing files outside Unity

```bash
curl -X POST http://localhost:7787/refresh
```

## With bearer token (when bridge is configured for auth)

```bash
TOKEN="your-token-here"
curl -X POST http://localhost:7787/menu \
     -H "Authorization: Bearer $TOKEN" \
     -H "Content-Type: application/json" \
     -d '{"path":"File/Save"}'
```

## Build APK then read result

```bash
# Trigger build
curl -X POST http://localhost:7787/invoke \
     -H "Content-Type: application/json" \
     -d '{"type":"YourNamespace.BuildScript","method":"BuildAndroid"}'

# Tail console for build messages
curl "http://localhost:7787/console?limit=20"
```
