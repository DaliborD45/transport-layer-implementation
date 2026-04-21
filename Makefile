PROJECT := ipk25-chat
EXECUTABLE := ipk25chat-client
RUNTIME ?= osx-arm64 
BUILD_DIR := build-tmp
ZIP_NAME := xdetkod00.zip

.PHONY: all clean


all: $(PROJECT).csproj
	dotnet publish $(PROJECT).csproj \
		-c Release \
		-r $(RUNTIME) \
		--self-contained true \
		-p:PublishSingleFile=true \
		-o $(BUILD_DIR) \
		-p:AssemblyName=$(EXECUTABLE) \
		-p:OutputName=$(EXECUTABLE)

	cp $(BUILD_DIR)/$(EXECUTABLE) ./$(EXECUTABLE)

clean:
	rm -rf $(BUILD_DIR) $(EXECUTABLE) 
	rm -rf xdetkod00.zip
	rm -rf /obj

zip:
	zip -r $(ZIP_NAME) . -x "*/bin/*" "*/$(BUILD_DIR)/*" "*/obj/*" "*/tests/*"

